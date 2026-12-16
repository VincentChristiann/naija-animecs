using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Naija.Server
{
    public class Account { public string salt, hash; public Profile profile; public long created; }
    public class SessionToken { public string user; public long expires; }
    class StoreFile { public Dictionary<string, Account> accounts = new(); public Dictionary<string, SessionToken> tokens = new(); }

    /// <summary>Accounts + profiles, persisted as one JSON file (atomic writes). Thread-safe via the caller's lock (Hub.Gate).</summary>
    public sealed class Accounts
    {
        const int Iter = 150_000;
        static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = true };
        readonly string path; StoreFile data = new();
        readonly Dictionary<string, (int fails, DateTime until)> lockouts = new();
        public bool Dirty;

        public Accounts(string file)
        {
            path = file;
            try { if (File.Exists(path)) data = JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path), Opt) ?? new StoreFile(); }
            catch (Exception e) { Console.Error.WriteLine("Could not read " + path + ": " + e.Message + " - starting empty (old file kept as .bad)"); try { File.Move(path, path + ".bad", true); } catch { } }
            foreach (var a in data.accounts.Values) a.profile?.MigrateLegacy();
            Prune();
        }

        public int Count => data.accounts.Count;
        public Account Get(string user) => user != null && data.accounts.TryGetValue(user.ToLowerInvariant(), out var a) ? a : null;

        static string Hash(string pw, byte[] salt) => Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pw), salt, Iter, HashAlgorithmName.SHA256, 32));

        public static string CleanName(string raw)
        {
            if (raw == null) return null; raw = raw.Trim();
            return raw.Length >= 3 && raw.Length <= 16 && raw.All(c => char.IsLetterOrDigit(c) && c < 128 || c == '_') ? raw : null;
        }

        public string Register(string user, string pw, out string token)
        {
            token = null;
            var name = CleanName(user);
            if (name == null) return "Username must be 3-16 letters, digits or _";
            if (pw == null || pw.Length < 6 || pw.Length > 64) return "Password must be 6-64 characters";
            if (data.accounts.ContainsKey(name.ToLowerInvariant())) return "That username is taken";
            if (data.accounts.Count >= 50_000) return "Server is full";
            var salt = RandomNumberGenerator.GetBytes(16);
            data.accounts[name.ToLowerInvariant()] = new Account { salt = Convert.ToHexString(salt), hash = Hash(pw, salt), profile = Profile.Fresh(name), created = DateTime.UtcNow.Ticks };
            token = NewToken(name.ToLowerInvariant()); Dirty = true; return null;
        }

        public string Login(string user, string pw, string ip, out string token)
        {
            token = null; var key = (user ?? "").ToLowerInvariant();
            string lk = ip + "|" + key;
            if (lockouts.TryGetValue(lk, out var lo) && lo.until > DateTime.UtcNow) return "Too many tries. Wait a minute.";
            var a = Get(key); bool ok = false;
            if (a != null && pw != null && pw.Length <= 64)
                ok = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(pw, Convert.FromHexString(a.salt))), Encoding.ASCII.GetBytes(a.hash));
            else Hash(pw ?? "", new byte[16]);                // keep timing similar for unknown users
            if (!ok)
            {
                int f = (lockouts.TryGetValue(lk, out lo) ? lo.fails : 0) + 1;
                lockouts[lk] = (f, f >= 5 ? DateTime.UtcNow.AddMinutes(1) : DateTime.MinValue);
                return "Wrong username or password";
            }
            lockouts.Remove(lk);
            token = NewToken(key); Dirty = true; return null;
        }

        string NewToken(string key)
        {
            var t = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            data.tokens[t] = new SessionToken { user = key, expires = DateTime.UtcNow.AddDays(30).Ticks };
            // keep at most 5 devices per account
            var mine = data.tokens.Where(k => k.Value.user == key).OrderBy(k => k.Value.expires).ToList();
            foreach (var old in mine.Take(Math.Max(0, mine.Count - 5))) data.tokens.Remove(old.Key);
            return t;
        }

        public string UserForToken(string token)
        {
            if (token == null || !data.tokens.TryGetValue(token, out var s)) return null;
            if (s.expires < DateTime.UtcNow.Ticks) { data.tokens.Remove(token); Dirty = true; return null; }
            return data.accounts.ContainsKey(s.user) ? s.user : null;
        }
        public void Revoke(string token) { if (token != null && data.tokens.Remove(token)) Dirty = true; }
        public void RevokeAll(string user, string except = null)
        { foreach (var k in data.tokens.Where(t => t.Value.user == user && t.Key != except).Select(t => t.Key).ToList()) data.tokens.Remove(k); Dirty = true; }

        public string ChangePassword(string user, string oldPw, string newPw)
        {
            var a = Get(user); if (a == null) return "No such account";
            if (newPw == null || newPw.Length < 6 || newPw.Length > 64) return "New password must be 6-64 characters";
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(oldPw ?? "", Convert.FromHexString(a.salt))), Encoding.ASCII.GetBytes(a.hash))) return "Wrong password";
            var salt = RandomNumberGenerator.GetBytes(16); a.salt = Convert.ToHexString(salt); a.hash = Hash(newPw, salt); Dirty = true; return null;
        }

        void Prune() { long now = DateTime.UtcNow.Ticks; foreach (var k in data.tokens.Where(t => t.Value.expires < now).Select(t => t.Key).ToList()) data.tokens.Remove(k); }

        public void Save()
        {
            if (!Dirty) return; Dirty = false;
            try
            {
                var tmp = path + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(data, Opt)); File.Move(tmp, path, true);
            }
            catch (Exception e) { Console.Error.WriteLine("Save failed: " + e.Message); Dirty = true; }
        }
    }
}
