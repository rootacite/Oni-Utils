#!/usr/bin/env python3
"""End-to-end verification suite for Oni-Utils DebugBridge & HotPatchManager."""

import argparse
import concurrent.futures
import json
import os
import sys
import time
import urllib.error
import urllib.request

DEFAULT_DISCOVERY = os.path.expanduser(
    "~/.config/unity3d/Klei/Oxygen Not Included/mods/config/Oni-Utils/debug_server.json"
)
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
HOTPATCH_BIN_DIR = os.path.join(SCRIPT_DIR, "hotpatch_test", "bin", "Debug", "net48")


def resolve_port(explicit_port):
    if explicit_port:
        return explicit_port
    if os.path.exists(DEFAULT_DISCOVERY):
        with open(DEFAULT_DISCOVERY, "r", encoding="utf-8-sig") as f:
            data = json.load(f)
            if "port" in data:
                return int(data["port"])
    return 18765


def http_req(base_url, method, path, payload=None, timeout=10):
    url = base_url + path
    body_bytes = None
    headers = {}
    if payload is not None:
        body_bytes = json.dumps(payload).encode("utf-8")
        headers["Content-Type"] = "application/json; charset=utf-8"

    req = urllib.request.Request(url, data=body_bytes, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            raw = resp.read().decode("utf-8")
            try:
                parsed = json.loads(raw) if raw else None
            except json.JSONDecodeError:
                parsed = raw
            return resp.status, parsed
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8")
        try:
            parsed = json.loads(raw) if raw else None
        except json.JSONDecodeError:
            parsed = raw
        return e.code, parsed


def assert_eq(actual, expected, label):
    if actual != expected:
        raise AssertionError(f"{label}: expected {expected!r}, got {actual!r}")


def assert_true(cond, label):
    if not cond:
        raise AssertionError(label)


def main():
    parser = argparse.ArgumentParser(description="Test Oni-Utils DebugBridge & HotPatch framework")
    parser.add_argument("--port", type=int, default=None, help="Override debug server port")
    args = parser.parse_args()

    port = resolve_port(args.port)
    base_url = f"http://127.0.0.1:{port}"
    print(f"Target debug bridge: {base_url}")

    v1_dll = os.path.join(HOTPATCH_BIN_DIR, "TestHotPatch_V1.dll")
    v2_dll = os.path.join(HOTPATCH_BIN_DIR, "TestHotPatch_V2.dll")
    broken_dll = os.path.join(HOTPATCH_BIN_DIR, "TestHotPatch_Broken.dll")

    for p in (v1_dll, v2_dll, broken_dll):
        if not os.path.exists(p):
            print(f"ERROR: Missing test DLL: {p}")
            return 2

    passed = 0
    failed = 0

    def run_case(name, fn):
        nonlocal passed, failed
        try:
            detail = fn()
            passed += 1
            suffix = f" ({detail})" if detail else ""
            print(f"[PASS] {name}{suffix}")
        except Exception as exc:
            failed += 1
            print(f"[FAIL] {name}: {exc}")

    def test_1_health_and_routes():
        code, health = http_req(base_url, "GET", "/health")
        assert_eq(code, 200, "GET /health status")
        assert_true(health.get("ok") is True, "health.ok")
        assert_eq(health.get("host"), "127.0.0.1", "health.host")

        code, routes_data = http_req(base_url, "GET", "/routes")
        assert_eq(code, 200, "GET /routes status")
        route_paths = {r["path"] for r in routes_data.get("routes", [])}
        for required in ("/health", "/routes", "/debug/probe", "/config", "/hotpatch/list", "/game/worlds"):
            assert_true(required in route_paths, f"missing route {required}")
        return f"scene={health.get('scene')}, routes={len(route_paths)}"

    def test_2_config_toggle_roundtrip():
        code, cfg0 = http_req(base_url, "GET", "/config")
        assert_eq(code, 200, "GET /config status")
        orig = bool(cfg0["enableSmartChoreRouting"])

        code, res1 = http_req(base_url, "POST", "/config", {
            "enableSmartChoreRouting": not orig,
            "persist": False,
        })
        assert_eq(code, 200, "POST /config flip status")
        assert_eq(res1["config"]["enableSmartChoreRouting"], not orig, "flipped value")

        code, res2 = http_req(base_url, "POST", "/config", {
            "enableSmartChoreRouting": orig,
            "persist": False,
        })
        assert_eq(code, 200, "POST /config restore status")
        assert_eq(res2["config"]["enableSmartChoreRouting"], orig, "restored value")
        return f"restored={orig}"

    def test_3_base_probe():
        # Clean up leftover test.probe if script is rerun
        http_req(base_url, "POST", "/hotpatch/unload", {"moduleId": "test.probe"})
        code, probe = http_req(base_url, "GET", "/debug/probe")
        assert_eq(code, 200, "GET /debug/probe status")
        assert_eq(probe["probeValue"], "base", "base probeValue")
        assert_eq(probe["probeMetric5"], 10, "base probeMetric5")
        return "base, 10"

    v1_gen = [0]

    def test_4_load_v1():
        code, load_res = http_req(base_url, "POST", "/hotpatch/load", {"path": v1_dll})
        assert_eq(code, 200, "load V1 status")
        assert_true(load_res.get("ok") is True, "load V1 ok")
        assert_eq(load_res.get("moduleId"), "test.probe", "V1 moduleId")
        gen = load_res.get("generation", 0)
        assert_true(gen >= 1, f"expected V1 generation >= 1, got {gen}")
        v1_gen[0] = gen

        code, probe = http_req(base_url, "GET", "/debug/probe")
        assert_eq(code, 200, "probe after V1")
        assert_eq(probe["probeValue"], "patched-by-v1", "V1 probeValue")
        assert_eq(probe["probeMetric5"], 50, "V1 probeMetric5")

        time.sleep(0.15)
        code, custom = http_req(base_url, "GET", "/test/probe")
        assert_eq(code, 200, "GET /test/probe status")
        assert_eq(custom["variant"], "V1", "custom route variant")
        assert_true(custom["updateTicks"] > 0, f"expected updateTicks > 0, got {custom['updateTicks']}")

        code, lst = http_req(base_url, "GET", "/hotpatch/list")
        assert_eq(code, 200, "GET /hotpatch/list status")
        active_ids = [m["moduleId"] for m in lst.get("active", [])]
        assert_true("test.probe" in active_ids, "test.probe should be active")
        return f"updateTicks={custom['updateTicks']}, gen={gen}"

    def test_5_reload_v2():
        code, load_res = http_req(base_url, "POST", "/hotpatch/load", {"path": v2_dll})
        assert_eq(code, 200, "load V2 status")
        assert_eq(load_res.get("version"), "2.0.0", "V2 version")
        assert_eq(load_res.get("generation"), v1_gen[0] + 1, "V2 generation")

        code, probe = http_req(base_url, "GET", "/debug/probe")
        assert_eq(code, 200, "probe after V2")
        assert_eq(probe["probeValue"], "patched-by-v2", "V2 probeValue")
        assert_eq(probe["probeMetric5"], 500, "V2 probeMetric5")

        code, custom = http_req(base_url, "GET", "/test/probe")
        assert_eq(code, 200, "GET /test/probe V2 status")
        assert_eq(custom["variant"], "V2", "V2 custom route variant")
        assert_eq(custom["previousVersion"], "1.0.0", "shared value preserved across reload")

        code, v2_only = http_req(base_url, "GET", "/test/v2-only")
        assert_eq(code, 200, "GET /test/v2-only status")
        assert_true(v2_only.get("ok") is True, "v2-only ok")
        return f"gen={load_res['generation']}, prev={custom['previousVersion']}"

    def test_6_broken_rollback():
        code, fail_res = http_req(base_url, "POST", "/hotpatch/load", {"path": broken_dll})
        assert_eq(code, 500, "load Broken expected HTTP 500")
        assert_true(fail_res.get("ok") is False, "load Broken ok=False")
        assert_true(bool(fail_res.get("stackTrace")), "load Broken stackTrace present")

        code, leak = http_req(base_url, "GET", "/test/broken-leak")
        assert_eq(code, 404, "broken route must be rolled back (404)")

        code, probe = http_req(base_url, "GET", "/debug/probe")
        assert_eq(code, 200, "probe after broken rollback")
        assert_eq(probe["probeValue"], "patched-by-v2", "V2 probe must remain intact")

        code, lst = http_req(base_url, "GET", "/hotpatch/list")
        active_ids = [m["moduleId"] for m in lst.get("active", [])]
        assert_true("test.broken" not in active_ids, "test.broken must not be listed active")
        return "atomic rollback verified"

    def test_7_unload_restores_base():
        code, un_res = http_req(base_url, "POST", "/hotpatch/unload", {"moduleId": "test.probe"})
        assert_eq(code, 200, "unload test.probe status")
        assert_true(un_res.get("ok") is True, "unload ok")

        code, probe = http_req(base_url, "GET", "/debug/probe")
        assert_eq(code, 200, "probe after unload")
        assert_eq(probe["probeValue"], "base", "probeValue restored to base")
        assert_eq(probe["probeMetric5"], 10, "probeMetric5 restored to 10")

        code1, _ = http_req(base_url, "GET", "/test/probe")
        code2, _ = http_req(base_url, "GET", "/test/v2-only")
        assert_eq(code1, 404, "/test/probe should be 404 after unload")
        assert_eq(code2, 404, "/test/v2-only should be 404 after unload")

        code, lst = http_req(base_url, "GET", "/hotpatch/list")
        assert_eq(len(lst.get("active", [])), 0, "no active hot-patches expected")
        return "cleanly restored"

    def test_8_game_introspection():
        for path in ("/game/worlds", "/game/dupes", "/game/chores?limit=20", "/smart-priority/state", "/logs?limit=20"):
            code, data = http_req(base_url, "GET", path)
            assert_eq(code, 200, f"GET {path} status")
            assert_true(isinstance(data, dict), f"GET {path} returns JSON object")
        code, worlds = http_req(base_url, "GET", "/game/worlds")
        return f"inGame={worlds.get('inGame')}, worlds={len(worlds.get('worlds', []))}"

    def test_9_concurrent_burst():
        def hit(i):
            path = "/health" if i % 2 == 0 else "/debug/probe"
            code, _ = http_req(base_url, "GET", path)
            return code

        with concurrent.futures.ThreadPoolExecutor(max_workers=10) as ex:
            results = list(ex.map(hit, range(10)))
        assert_true(all(c == 200 for c in results), f"unexpected codes: {results}")
        return "10/10 HTTP 200"

    run_case("1. Health & core routes", test_1_health_and_routes)
    run_case("2. Config read & non-persistent toggle", test_2_config_toggle_roundtrip)
    run_case("3. Base probe check", test_3_base_probe)
    run_case("4. Load HotPatch V1", test_4_load_v1)
    run_case("5. Reload HotPatch V2 (same moduleId)", test_5_reload_v2)
    run_case("6. Load Broken HotPatch & atomic rollback", test_6_broken_rollback)
    run_case("7. Unload HotPatch restores base", test_7_unload_restores_base)
    run_case("8. Game & algorithm introspection endpoints", test_8_game_introspection)
    run_case("9. Concurrent burst (10 parallel requests)", test_9_concurrent_burst)

    print(f"\nSummary: {passed} passed, {failed} failed")
    return 0 if failed == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
