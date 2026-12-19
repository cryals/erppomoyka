"""Summarize a Robust file log as one CSV row per active second and channel.

Use the default mode for server logs. For a single client's net.packet verbose
log pass --client-session LABEL. Client rows describe that client's observations.
Packet byte counts are encoded Robust messages, before transport overhead.
Server SEND rows are attempts and have no channel identifier in Robust logs.
An empty packet field means there were no packet trace records in that row.
"""

import argparse
import csv
import re
import sys
from collections import Counter, defaultdict


LINE = re.compile(r"^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.\d+)?(Z|[+-]\d\d:\d\d)? \[\w+\] ([\w.]+): (.*)$")
DROP = re.compile(r"Failed to send message (?:[\w.]+\.)?MsgState to (\S+) via Lidgren: Dropped$")
PACKET = re.compile(r"(SEND|RECV): (\w+) (?:\w+ )?(\d+)$")
FIELDS = ("dropped_states", "slow_loop", "entity_messages_to_server", "bytes_to_client",
          "state_messages", "state_bytes", "max_state_bytes")


def report(lines, client, output):
    writer = csv.writer(output)
    writer.writerow(("second", "scope", *FIELDS))
    second = None
    counts = defaultdict(Counter)

    def flush():
        for scope, row in counts.items():
            writer.writerow((second, scope, *(row.get(field, "") for field in FIELDS)))
        counts.clear()

    for line in lines:
        match = LINE.match(line.rstrip("\r\n"))
        if not match:
            continue
        stamp, offset, sawmill, message = match.groups()
        stamp += offset or ""
        if stamp != second:
            flush()
            second = stamp
        if not client and sawmill == "net" and (drop := DROP.fullmatch(message)):
            counts[drop[1]]["dropped_states"] += 1
        elif not client and message == "MainLoop: Cannot keep up!":
            counts["server"]["slow_loop"] += 1
        elif sawmill == "net.packet" and (packet := PACKET.fullmatch(message)):
            direction, kind, length = packet.groups()
            size = int(length)
            if direction == ("RECV" if client else "SEND"):
                row = counts[client or "server"]
                row["bytes_to_client"] += size
                if kind == "MsgState":
                    row["state_messages"] += 1
                    row["state_bytes"] += size
                    row["max_state_bytes"] = max(row["max_state_bytes"], size)
            elif kind == "MsgEntity":
                counts[client or "server"]["entity_messages_to_server"] += 1
    flush()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", help="Robust text log (ISO timestamps)")
    parser.add_argument("--client-session", help="label for a log from one client connection")
    args = parser.parse_args()
    with open(args.log, encoding="utf-8-sig", errors="replace") as source:
        report(source, args.client_session, sys.stdout)
