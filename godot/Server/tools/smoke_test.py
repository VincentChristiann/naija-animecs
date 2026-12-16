import sys; sys.argv=[sys.argv[0],sys.argv[1]]
exec(open(__import__("os").path.join(__import__("os").path.dirname(__file__), "net_client_helpers.py")).read())
# --- auth
bad=C("bad"); bad.send(t="register",username="x",password="secret1"); print("short name:", bad.wait("error")["msg"])
bad.send(t="login",username="nobody",password="secret1"); print("bad login:", bad.wait("error")["msg"])
bad.send(t="profile"); print("unauth profile:", bad.wait("error")["msg"])
a=reg("alice"); print("alice deck", len(a.profile["deck"]), "naira", a.profile["naira"], "collection", len(a.profile["collection"]))
dup=C("dup"); dup.send(t="register",username="Alice",password="secret1"); print("dup:", dup.wait("error")["msg"])
# --- shop
a.send(t="buy_pack",pack="street"); p=a.wait("pack"); print("street pack:",p["cards"],"naira",p["profile"]["naira"])
a.send(t="buy_pack",pack="legend"); print("legend w/o money:", a.wait("error")["msg"])
a.send(t="buy_pack",pack="free"); p=a.wait("pack"); print("free:",len(p["cards"]),"cards")
a.send(t="buy_pack",pack="free"); print("free again:", a.wait("error")["msg"])
a.send(t="set_deck",deck=["nope"]*3); print("bad deck:", a.wait("error")["msg"])
while not a.q.empty(): a.q.get()
a.send(t="upgrade",id="jollof_boost"); pr=a.wait("profile")["profile"]; print("upgrade ->", [x for x in pr["powerups"]], "naira", pr["naira"])
a.send(t="set_equipped",equipped=["jollof_boost","jollof_boost"]); print("dupe loadout:", a.wait("error")["msg"])
# --- resume
r=C("resume"); r.send(t="resume",token=a.token); au=r.wait("auth"); print("resume ok", au["username"])
# alice's first connection is kicked
print("old session:", a.wait("loggedout")["t"])
# --- practice game vs bots (1v1 fills after 12s or immediately with queue_bots)
r.send(t="quick",mode="1v1"); r.wait("queue"); r.send(t="queue_bots"); st=r.wait("start"); r.seat=st["seat"]; print("start", st["mode"], "rated", st["rated"])
m,n=play(r); print("practice game over: won",m["won"],"naira",m["naira"],"actions",n)
# --- two humans 1v1 (rated)
b=reg("bob")
r.send(t="quick",mode="1v1"); b.send(t="quick",mode="1v1")
sa=r.wait("start"); sb=b.wait("start"); r.seat=sa["seat"]; b.seat=sb["seat"]; print("rated", sa["rated"], sb["rated"])
res={}
def go(c,k): res[k]=play(c)
ts=[threading.Thread(target=go,args=(r,"a")),threading.Thread(target=go,args=(b,"b"))]
[t.start() for t in ts]; [t.join(150) for t in ts]
print("results:", {k:(v[0]["won"],v[0]["naira"],v[0]["trophies"]) for k,v in res.items()})
# --- room with host starting vs bots, 2v2
r.send(t="create_room",mode="2v2"); rm=r.wait("room"); print("room",rm["code"],rm["need"])
b.send(t="join_room",code=rm["code"].lower()); r.wait("room"); r.send(t="start_room"); x=r.wait("start"); y=b.wait("start"); r.seat=x["seat"]; b.seat=y["seat"]
res={}
ts=[threading.Thread(target=go,args=(r,"a")),threading.Thread(target=go,args=(b,"b"))]
[t.start() for t in ts]; [t.join(170) for t in ts]
print("2v2:", {k:(v[0]["won"],v[0]["naira"]) for k,v in res.items()})
