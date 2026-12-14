"""Server-side accounts: SQLite storage, scrypt password hashing, session tokens, throttling.

Design notes
  * Passwords are never stored: only `scrypt$logN$r$p$salt$hash` strings (random 16-byte salt per account).
  * Session tokens are 256-bit random values handed to the client once; only their SHA-256 is stored, so a
    leaked database can't be replayed. Tokens expire (30 days) and can be revoked (logout / password change).
  * The player's profile (coins, collection, decks, story progress) lives here and ONLY changes through the
    rules in `profile.Profile`, so the client can't invent cards or coins.
  * Profile operations are plain synchronous functions that the server calls from its single event-loop
    thread without awaiting in between, so read-modify-write is atomic. Slow work (scrypt) is exposed as
    separate pure functions so the server can run them in an executor.
  * Passwords travel in the clear unless the server is run with TLS (see server.py --tls-cert)."""
from __future__ import annotations

import hashlib
import hmac
import json
import os
import re
import secrets
import sqlite3
import threading
import time
from collections import defaultdict, deque
from typing import Optional

from ..profile import Profile

USERNAME_RE = re.compile(r"^[A-Za-z0-9_]{3,16}$")
MIN_PASSWORD, MAX_PASSWORD = 8, 128
TOKEN_TTL = 30 * 24 * 3600
MAX_TOKENS = 10
SCRYPT_LOGN, SCRYPT_R, SCRYPT_P = 14, 8, 1


class AuthError(Exception):
    """Rejected authentication / registration (message is safe to show to the player)."""


# ---------------------------------------------------------------- password hashing (CPU heavy: run in an executor)
def hash_password(password: str, logn=SCRYPT_LOGN) -> str:
    salt = secrets.token_bytes(16)
    h = hashlib.scrypt(password.encode("utf-8"), salt=salt, n=1 << logn, r=SCRYPT_R, p=SCRYPT_P, dklen=32,
                       maxmem=128 * 1024 * 1024)
    return f"scrypt${logn}${SCRYPT_R}${SCRYPT_P}${salt.hex()}${h.hex()}"


def verify_password(password: str, stored: str) -> bool:
    try:
        kind, logn, r, p, salt, want = stored.split("$")
        if kind != "scrypt":
            return False
        h = hashlib.scrypt(password.encode("utf-8"), salt=bytes.fromhex(salt), n=1 << int(logn), r=int(r), p=int(p),
                           dklen=32, maxmem=128 * 1024 * 1024)
        return hmac.compare_digest(h, bytes.fromhex(want))
    except (ValueError, TypeError):
        return False


DUMMY_HASH = hash_password("not-a-real-password")      # verified against for unknown users (equalises timing)


def check_username(raw) -> str:
    if not isinstance(raw, str) or not USERNAME_RE.match(raw):
        raise AuthError("Username: 3-16 letters, numbers or underscore")
    return raw


def check_password(raw, username: str = "") -> str:
    if not isinstance(raw, str) or not (MIN_PASSWORD <= len(raw) <= MAX_PASSWORD):
        raise AuthError(f"Password must be {MIN_PASSWORD}-{MAX_PASSWORD} characters")
    if raw.lower() == username.lower():
        raise AuthError("Password can't be your username")
    return raw


class Throttle:
    """Sliding-window limiter: at most `limit` events per `window` seconds per key."""
    def __init__(self, limit: int, window: float):
        self.limit, self.window = limit, window
        self._hits: dict[str, deque] = defaultdict(deque)

    def _trim(self, key, now):
        q = self._hits[key]
        while q and now - q[0] > self.window:
            q.popleft()
        if not q:
            self._hits.pop(key, None)
        return q

    def blocked(self, key: str) -> bool:
        return len(self._trim(key, time.monotonic())) >= self.limit

    def hit(self, key: str):
        now = time.monotonic()
        if len(self._hits) > 20_000:                 # bound memory: drop keys whose window has fully expired
            for k in [k for k, q in self._hits.items() if not q or now - q[-1] > self.window]:
                del self._hits[k]
        self._trim(key, now)
        self._hits[key].append(now)

    def reset(self, key: str):
        self._hits.pop(key, None)


class StoredProfile(Profile):
    """A Profile bound to one account row: every mutation is written straight back."""
    def __init__(self, store: "AccountStore", account_id: int):
        super().__init__()
        self._store, self.account_id = store, account_id

    def _changed(self):
        self._store._save_profile(self.account_id, self)


SCHEMA = """
CREATE TABLE IF NOT EXISTS accounts (
  id         INTEGER PRIMARY KEY,
  username   TEXT NOT NULL UNIQUE COLLATE NOCASE,
  display    TEXT NOT NULL,
  pw         TEXT NOT NULL,
  created    INTEGER NOT NULL,
  last_login INTEGER
);
CREATE TABLE IF NOT EXISTS tokens (
  hash       TEXT PRIMARY KEY,
  account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
  expires    INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS tokens_account ON tokens(account_id);
CREATE TABLE IF NOT EXISTS profiles (
  account_id INTEGER PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
  data       TEXT NOT NULL,
  updated    INTEGER NOT NULL
);
"""


class AccountStore:
    def __init__(self, path: str = ":memory:"):
        if path != ":memory:":
            os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        self._lock = threading.RLock()
        self.db = sqlite3.connect(path, check_same_thread=False, isolation_level=None)
        self.db.execute("PRAGMA foreign_keys=ON")
        if path != ":memory:":
            self.db.execute("PRAGMA journal_mode=WAL")
            try:
                os.chmod(path, 0o600)
            except OSError:
                pass
        self.db.executescript(SCHEMA)

    def close(self):
        with self._lock:
            self.db.close()

    # ---------------------------------------------------------------- accounts
    def create_account(self, username: str, pw_hash: str) -> int:
        """Insert account + fresh starter profile. Raises AuthError if the name is taken."""
        with self._lock:
            try:
                self.db.execute("BEGIN IMMEDIATE")
                cur = self.db.execute("INSERT INTO accounts(username, display, pw, created) VALUES (?,?,?,?)",
                                      (username, username, pw_hash, int(time.time())))
                aid = cur.lastrowid
                data = json.dumps(Profile().to_dict(), separators=(",", ":"))
                self.db.execute("INSERT INTO profiles(account_id, data, updated) VALUES (?,?,?)",
                                (aid, data, int(time.time())))
                self.db.execute("COMMIT")
                return aid
            except sqlite3.IntegrityError:
                self.db.execute("ROLLBACK")
                raise AuthError("That username is taken")
            except Exception:
                if self.db.in_transaction:
                    self.db.execute("ROLLBACK")
                raise

    def credentials(self, username: str) -> Optional[tuple[int, str, str]]:
        """(account_id, display, pw_hash) or None."""
        with self._lock:
            row = self.db.execute("SELECT id, display, pw FROM accounts WHERE username=?", (username,)).fetchone()
        return tuple(row) if row else None

    def set_password(self, account_id: int, pw_hash: str):
        with self._lock:
            self.db.execute("UPDATE accounts SET pw=? WHERE id=?", (pw_hash, account_id))
            self.db.execute("DELETE FROM tokens WHERE account_id=?", (account_id,))     # sign out everywhere

    def password_hash(self, account_id: int) -> Optional[str]:
        with self._lock:
            row = self.db.execute("SELECT pw FROM accounts WHERE id=?", (account_id,)).fetchone()
        return row[0] if row else None

    def delete_account(self, account_id: int):
        with self._lock:
            self.db.execute("DELETE FROM accounts WHERE id=?", (account_id,))

    def count(self) -> int:
        with self._lock:
            return self.db.execute("SELECT COUNT(*) FROM accounts").fetchone()[0]

    # ---------------------------------------------------------------- tokens
    @staticmethod
    def _th(token: str) -> str:
        return hashlib.sha256(token.encode("utf-8")).hexdigest()

    def issue_token(self, account_id: int) -> str:
        token = secrets.token_urlsafe(32)
        now = int(time.time())
        with self._lock:
            self.db.execute("DELETE FROM tokens WHERE expires < ?", (now,))
            self.db.execute("INSERT INTO tokens(hash, account_id, expires) VALUES (?,?,?)",
                            (self._th(token), account_id, now + TOKEN_TTL))
            self.db.execute("""DELETE FROM tokens WHERE account_id=? AND hash NOT IN
                               (SELECT hash FROM tokens WHERE account_id=? ORDER BY rowid DESC LIMIT ?)""",
                            (account_id, account_id, MAX_TOKENS))
            self.db.execute("UPDATE accounts SET last_login=? WHERE id=?", (now, account_id))
        return token

    def authenticate(self, token) -> Optional[tuple[int, str]]:
        if not isinstance(token, str) or not (20 <= len(token) <= 100):
            return None
        with self._lock:
            row = self.db.execute("""SELECT a.id, a.display FROM tokens t JOIN accounts a ON a.id=t.account_id
                                     WHERE t.hash=? AND t.expires>?""", (self._th(token), int(time.time()))).fetchone()
        return (row[0], row[1]) if row else None

    def revoke(self, token: str):
        with self._lock:
            self.db.execute("DELETE FROM tokens WHERE hash=?", (self._th(token),))

    # ---------------------------------------------------------------- profiles
    def profile(self, account_id: int) -> StoredProfile:
        with self._lock:
            row = self.db.execute("SELECT data FROM profiles WHERE account_id=?", (account_id,)).fetchone()
        p = StoredProfile(self, account_id)
        if row:
            try:
                p.apply(json.loads(row[0]))
            except ValueError:
                pass
        return p

    def _save_profile(self, account_id: int, p: Profile):
        data = json.dumps(p.to_dict(), separators=(",", ":"))
        with self._lock:
            self.db.execute("UPDATE profiles SET data=?, updated=? WHERE account_id=?", (data, int(time.time()), account_id))
