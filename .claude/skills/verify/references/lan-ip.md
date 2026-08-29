# Checking the server LAN IP

Moved verbatim out of `SKILL.md` by FlowOS#4713 — the skill exceeded the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction. Read it from
here when the router points you at it.

## Checking the server LAN IP

```bash
ip addr show | grep "inet " | grep -v 127.0.0.1
# → e.g. 172.20.10.3/28 on wlo1 — READ IT, never carry one over
```

**You almost certainly do not need this value.** The shooters run in the CDP container and address
`http://host.containers.internal:5000`, which resolves to the host gateway whatever DHCP hands out; from
the host itself, `http://127.0.0.1:5000` cannot go stale. The LAN IP matters only when a **remote agent on
the LAN** must reach this dev server. (This line used to say "use the LAN IP in Playwright scripts" —
wrong twice over: Playwright does not run on this host at all, per *Why not Chrome DevTools MCP, and why
not Playwright either* above, and the container path made the LAN address unnecessary.)

**This value is a DHCP lease, not a property of the host, and a stale one fails in the most misleading way there is (#3332).** This line used to print `192.168.50.117` as if it were the answer; the laptop later moved networks and became `172.20.10.3`. A readiness poll against the old address does not error — it *hangs*, so `curl` sits there and the dev server looks like it never finished starting. It cost most of an hour of restarting a perfectly healthy server, and produced a confident bug report about the demo seeder hanging on re-seed, which was pure fiction (measured afterwards: 34s to serve, seeded, against an already-seeded DB).

So: **read the IP at the start of every session**, and when a server "won't start", check `http://127.0.0.1:5000/` **before** concluding anything about the app — loopback cannot be stale. The tell is a poll that times out while `ss -ltnp` shows the port bound by a live PID: a bound port with no response is a *reachability* problem, not a startup one. (The CDP container is unaffected — it addresses `host.containers.internal`, which resolves to the host gateway whatever the LAN hands out.)

