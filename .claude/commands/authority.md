Review $ARGUMENTS against the networking rules in CLAUDE.md.

For every networked behaviour in this file, answer:
1. Who owns this state: server/host or the owning client?
2. What happens if the owner (or the host) disconnects mid-action?
3. Is any physics being simulated on a non-authoritative peer?
4. Is anything synced per-frame that could be event-driven?
5. Can a malicious client send an RPC value that breaks the server
   (out-of-range index, huge dig radius/range, spoofed client id)?

List violations with file and line. Do not fix anything yet.
