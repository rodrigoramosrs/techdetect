#!/usr/bin/env python3
"""Smoke client for the TechDetect MCP stdio server.

Usage: python3 scripts/mcp-smoke.py <path-to-TechDetect.Cli[.exe]>
Exercises initialize, tools/list, get_catalog_info and detect_technology
against https://example.com (expects Cloudflare in the result).
"""
import json
import queue
import subprocess
import sys
import threading
import time


def main():
    exe = sys.argv[1] if len(sys.argv) > 1 else "src/TechDetect.Cli/bin/Release/net10.0/TechDetect.Cli.exe"
    proc = subprocess.Popen([exe, "--mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, text=True, bufsize=1)
    lines = queue.Queue()

    def reader(stream, tag):
        for line in stream:
            lines.put((tag, line.rstrip()))

    threading.Thread(target=reader, args=(proc.stdout, "OUT"), daemon=True).start()
    threading.Thread(target=reader, args=(proc.stderr, "ERR"), daemon=True).start()

    def send(obj):
        proc.stdin.write(json.dumps(obj) + chr(10))
        proc.stdin.flush()

    def wait_for(wanted_id, seconds=60):
        end = time.time() + seconds
        while time.time() < end:
            try:
                tag, line = lines.get(timeout=0.3)
            except queue.Empty:
                continue
            if tag != "OUT":
                continue
            try:
                obj = json.loads(line)
            except Exception:
                continue
            if obj.get("id") == wanted_id:
                return obj
        raise TimeoutError("no response for id " + str(wanted_id))

    send({"jsonrpc": "2.0", "id": 1, "method": "initialize",
          "params": {"protocolVersion": "2025-06-18", "capabilities": {},
                     "clientInfo": {"name": "techdetect-smoke", "version": "0"}}})
    init = wait_for(1)
    info = init["result"]["serverInfo"]
    print("INIT server=" + info["name"] + " version=" + info["version"] + " protocol=" + init["result"]["protocolVersion"])

    send({"jsonrpc": "2.0", "method": "notifications/initialized"})
    send({"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}})
    tools = wait_for(2)
    names = [t["name"] for t in tools["result"]["tools"]]
    print("TOOLS=" + ",".join(names))
    for expected in ("detect_technology", "detect_many", "get_catalog_info"):
        if expected not in names:
            raise AssertionError("missing tool " + expected)

    send({"jsonrpc": "2.0", "id": 3, "method": "tools/call",
          "params": {"name": "get_catalog_info", "arguments": {}}})
    catalog = wait_for(3)
    print("CATALOG=" + catalog["result"]["content"][0]["text"].replace(chr(10), " "))

    send({"jsonrpc": "2.0", "id": 4, "method": "tools/call",
          "params": {"name": "detect_technology", "arguments": {"url": "https://example.com"}}})
    detected = wait_for(4, seconds=120)
    text = detected["result"]["content"][0]["text"]
    if "Cloudflare" not in text:
        raise AssertionError("Cloudflare not found in detect_technology result: " + text[:500])
    print("DETECT contains Cloudflare: OK")

    proc.stdin.close()
    try:
        return_code = proc.wait(timeout=15)
    except Exception:
        proc.kill()
        return_code = proc.wait()
    print("EXIT=" + str(return_code))
    if return_code != 0:
        raise AssertionError("server exit code " + str(return_code))
    print("MCP SMOKE PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
