#!/usr/bin/env python3
"""Inspect live Oni-Utils SmartChoreRouter state, parameters, and decisions."""

import argparse
import json
import os
import sys
import urllib.parse
import urllib.request

DEFAULT_DISCOVERY = os.path.expanduser(
    "~/.config/unity3d/Klei/Oxygen Not Included/mods/config/Oni-Utils/debug_server.json"
)


def resolve_port(explicit_port):
    if explicit_port:
        return explicit_port
    if os.path.exists(DEFAULT_DISCOVERY):
        with open(DEFAULT_DISCOVERY, "r", encoding="utf-8-sig") as f:
            data = json.load(f)
            if "port" in data:
                return int(data["port"])
    return 18765


def get_json(base_url, path):
    with urllib.request.urlopen(base_url + path, timeout=10) as resp:
        return json.loads(resp.read().decode("utf-8"))


def post_json(base_url, path, payload=None):
    data = json.dumps(payload or {}).encode("utf-8")
    req = urllib.request.Request(
        base_url + path,
        data=data,
        headers={"Content-Type": "application/json; charset=utf-8"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=10) as resp:
        return json.loads(resp.read().decode("utf-8"))


def main():
    parser = argparse.ArgumentParser(description="Inspect Oni-Utils SmartChoreRouter telemetry")
    parser.add_argument("--port", type=int, default=None)
    parser.add_argument("--limit", type=int, default=20)
    parser.add_argument("--dupe", type=str, default=None)
    parser.add_argument("--changed-only", action="store_true")
    parser.add_argument("--params", action="store_true", help="Show routing parameters")
    parser.add_argument("--reset", action="store_true", help="Reset routing stats and decision buffer")
    args = parser.parse_args()

    port = resolve_port(args.port)
    base_url = f"http://127.0.0.1:{port}"

    if args.reset:
        res = post_json(base_url, "/routing/reset-stats")
        print(json.dumps(res, indent=2, ensure_ascii=False))
        return 0

    if args.params:
        res = get_json(base_url, "/routing/params")
        print(json.dumps(res, indent=2, ensure_ascii=False))
        return 0

    state = get_json(base_url, "/routing/state")
    print("=== ROUTING STATE ===")
    print(f"Enabled: {state.get('enabled')}")
    print(f"Stats:   {json.dumps(state.get('stats'), ensure_ascii=False)}")
    res_list = state.get("activeReservations", [])
    if res_list:
        print(f"Active Reservations ({len(res_list)}):")
        for r in res_list:
            print(f"  - {r['targetName']} -> {r['ownerName']} ({r['reason']}, fetch={r['allowFetch']}, build={r['allowBuild']})")
    mem_list = state.get("chainMemories", [])
    if mem_list:
        print(f"Chain Memories ({len(mem_list)}):")
        for m in mem_list:
            print(f"  - {m['dupeName']}: {m['kind']} @ cell {m['cell']} (t={m['recordedSimTime']:.1f})")

    query = {"limit": str(args.limit)}
    if args.dupe:
        query["dupe"] = args.dupe
    if args.changed_only:
        query["changedOnly"] = "true"
    qs = urllib.parse.urlencode(query)
    decisions = get_json(base_url, f"/routing/decisions?{qs}").get("decisions", [])

    print(f"\n=== DECISIONS ({len(decisions)}) ===")
    for d in decisions:
        mark = "REORDER" if d["changedFromVanilla"] else "SAME"
        print(f"[c{d['cycle']} t={d['simTime']:.1f}] {d['dupeName']} ({mark}, n={d['candidateCount']}): vanilla={d['vanillaTop']} -> chosen={d['chosen']}")
        for c in d.get("topCandidates", [])[:3]:
            res = f" res={c['reserved']}" if c.get("reserved") else ""
            print(f"    b={c['band']} u={c['utility']:.1f} {c['choreType']}@{c['target']} p={c['personal']}/m={c['master']} mv={c['tMove']:.1f} wk={c['tWork']:.1f} sp={c['bSpec']:.0f} qk={c['bQuick']:.0f} ch={c['bChain']:.0f} ag={c['bAge']:.0f}{res}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
