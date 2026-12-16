import json, socket, threading, time, sys, queue
PORT=int(sys.argv[1])
class C:
    def __init__(s,name):
        s.sock=socket.create_connection(("127.0.0.1",PORT)); s.f=s.sock.makefile("rb"); s.name=name; s.q=queue.Queue(); s.view=None; s.seat=None
        threading.Thread(target=s.rd,daemon=True).start()
    def rd(s):
        for line in s.f:
            m=json.loads(line); s.q.put(m)
    def send(s,**m): s.sock.sendall((json.dumps(m)+"\n").encode())
    def wait(s,t,timeout=15):
        end=time.time()+timeout
        while time.time()<end:
            try: m=s.q.get(timeout=0.2)
            except queue.Empty: continue
            if m["t"]==t: return m
            if m["t"]=="error": print(s.name,"ERR",m["msg"])
        raise Exception(f"{s.name}: timeout waiting {t}")
def play(c, maxsecs=120):
    """Plays a naive game until 'over'. Returns over message."""
    end=time.time()+maxsecs; n=0
    while time.time()<end:
        try: m=c.q.get(timeout=0.3)
        except queue.Empty: continue
        if m["t"]=="over": return m,n
        if m["t"]=="start": c.seat=m["seat"]
        if m["t"]=="error": c.send(t="action",k="end"); continue
        if m["t"]!="state": continue
        v=m["view"]; me=v["players"][c.seat]
        if v["current"]!=c.seat or v["winner"] is not None: continue
        # try: play a card, else use a move on the first enemy, else end
        acted=False
        if me["hand"] and len(me["board"])<3:
            c.send(t="action",k="play",i=0); acted=True
        else:
            foes=[f for p in v["players"] if p["team"]!=me["team"] for f in p["board"]]
            for f in me["board"]:
                if not f["acted"] and f["stun"]<=0 and foes:
                    c.send(t="action",k="move",f=f["uid"],m=0,tg=foes[0]["uid"]); acted=True; break
        if not acted: c.send(t="action",k="end")
        n+=1
    raise Exception("game did not finish")
def reg(name,pw="secret1"):
    c=C(name); c.send(t="hello"); c.wait("welcome"); c.send(t="register",username=name,password=pw); a=c.wait("auth"); c.profile=a["profile"]; c.token=a["token"]; return c
