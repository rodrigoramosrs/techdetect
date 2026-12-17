#!/usr/bin/env python3
"""Keep the embedded Wappalyzer catalog current with enthec/webappanalyzer.

Subcommands (stdout carries key=value lines for GitHub Actions outputs;
human-readable notes go to stderr):

  check   Compare upstream HEAD with the state file and the minimum
          interval guard. Prints changed=/upstream_sha=/reason=.
  merge   Download the split technology files at the upstream SHA, merge
          them, and rewrite data/*.json only where content changed.
          Prints data_changed=/upstream_sha=/technologies=.
  bump    Increment the patch component of <Version> in the library
          project, and record it in the state file. Prints new_version=.
"""
import argparse
import datetime
import json
import os
import re
import sys
import urllib.request

UPSTREAM_REPO = "enthec/webappanalyzer"
API_BASE = "https://api.github.com"
RAW_BASE = "https://raw.githubusercontent.com/" + UPSTREAM_REPO
NL = chr(10)


def log(message):
    print(message, file=sys.stderr)


def request(url, accept=None):
    headers = {"User-Agent": "techdetect-catalog-updater"}
    if accept:
        headers["Accept"] = accept
    token = os.environ.get("GITHUB_TOKEN")
    if token:
        headers["Authorization"] = "Bearer " + token
    return urllib.request.Request(url, headers=headers)


def get_json(url):
    with urllib.request.urlopen(request(url, "application/vnd.github+json"), timeout=120) as response:
        return json.loads(response.read().decode("utf-8"))


def get_text(url):
    with urllib.request.urlopen(request(url), timeout=300) as response:
        return response.read().decode("utf-8")


def latest_upstream_sha():
    data = get_json(API_BASE + "/repos/" + UPSTREAM_REPO + "/commits/main")
    return data["sha"]


def load_json_file(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def canonical(value):
    return json.dumps(value, sort_keys=True, ensure_ascii=False)


def parse_instant(text):
    return datetime.datetime.fromisoformat(text.replace("Z", "+00:00"))


def now_utc():
    return datetime.datetime.now(datetime.timezone.utc)


def current_package_version(project_file):
    with open(project_file, encoding="utf-8") as handle:
        text = handle.read()
    match = re.search(r"<Version>([^<]+)</Version>", text)
    if not match:
        raise SystemExit("No <Version> found in " + project_file)
    return match.group(1)


def write_state(path, state):
    directory = os.path.dirname(path)
    if directory:
        os.makedirs(directory, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline=NL) as handle:
        json.dump(state, handle, indent=2, ensure_ascii=False)
        handle.write(NL)


def cmd_check(args):
    state = load_json_file(args.state_file) if os.path.exists(args.state_file) else {}
    upstream_sha = latest_upstream_sha()
    changed = False
    reason = "unchanged"
    if args.force:
        changed = True
        reason = "forced"
    elif upstream_sha != state.get("upstreamCommit"):
        last = state.get("updatedAtUtc")
        too_recent = False
        if last and args.min_interval_days > 0:
            age_days = (now_utc().date() - parse_instant(last).date()).days
            too_recent = age_days < args.min_interval_days
            log("Last catalog update was " + str(age_days) + " day(s) ago; minimum interval is " + str(args.min_interval_days) + " day(s).")
        if too_recent:
            reason = "interval"
        else:
            changed = True
            reason = "new-upstream-commit"
    log("Upstream " + UPSTREAM_REPO + "@main = " + upstream_sha)
    log("State upstreamCommit = " + str(state.get("upstreamCommit")))
    log("changed=" + str(changed).lower() + " reason=" + reason)
    print("changed=" + str(changed).lower())
    print("upstream_sha=" + upstream_sha)
    print("reason=" + reason)
    return 0


def merged_catalog(sha):
    listing = get_json(API_BASE + "/repos/" + UPSTREAM_REPO + "/contents/src/technologies?ref=" + sha)
    merged = {}
    for item in listing:
        name = item["name"]
        if not name.endswith(".json"):
            continue
        data = json.loads(get_text(RAW_BASE + "/" + sha + "/src/technologies/" + name))
        for key, value in data.items():
            if key in merged:
                raise SystemExit("Duplicate technology across upstream files: " + key)
            merged[key] = value
    categories = json.loads(get_text(RAW_BASE + "/" + sha + "/src/categories.json"))
    groups = json.loads(get_text(RAW_BASE + "/" + sha + "/src/groups.json"))
    return merged, categories, groups


def write_if_changed(path, new_value, sort_technologies):
    new = dict(sorted(new_value.items(), key=lambda kv: kv[0].lower())) if sort_technologies else new_value
    if os.path.exists(path):
        try:
            if canonical(load_json_file(path)) == canonical(new_value):
                return False
        except Exception:
            pass
    with open(path, "w", encoding="utf-8", newline=NL) as handle:
        json.dump(new, handle, ensure_ascii=False, indent=2)
        handle.write(NL)
    return True


def cmd_merge(args):
    sha = args.upstream_sha or latest_upstream_sha()
    technologies, categories, groups = merged_catalog(sha)
    if len(technologies) < 1000:
        raise SystemExit("Refusing to write suspiciously small catalog: " + str(len(technologies)) + " technologies")
    changed_files = []
    if write_if_changed(os.path.join(args.data_dir, "technologies.json"), technologies, True):
        changed_files.append("technologies.json")
    if write_if_changed(os.path.join(args.data_dir, "categories.json"), categories, False):
        changed_files.append("categories.json")
    if write_if_changed(os.path.join(args.data_dir, "groups.json"), groups, False):
        changed_files.append("groups.json")
    state = {
        "upstreamRepository": UPSTREAM_REPO,
        "upstreamCommit": sha,
        "updatedAtUtc": now_utc().strftime("%Y-%m-%dT%H:%M:%SZ"),
        "packageVersion": current_package_version(args.project_file),
    }
    write_state(args.state_file, state)
    log("Merged " + str(len(technologies)) + " technologies, " + str(len(categories)) + " categories, " + str(len(groups)) + " groups from " + sha)
    log("Changed files: " + (", ".join(changed_files) if changed_files else "(none)"))
    print("data_changed=" + str(len(changed_files) > 0).lower())
    print("upstream_sha=" + sha)
    print("technologies=" + str(len(technologies)))
    return 0


def cmd_bump(args):
    with open(args.project_file, encoding="utf-8") as handle:
        text = handle.read()
    match = re.search(r"<Version>([^<]+)</Version>", text)
    if not match:
        raise SystemExit("No <Version> found in " + args.project_file)
    current = match.group(1)
    core = current.split("-")[0].split("+")[0]
    parts = core.split(".")
    while len(parts) < 3:
        parts.append("0")
    parts[2] = str(int(parts[2]) + 1)
    new_version = ".".join(parts[:3])
    text = text[:match.start(1)] + new_version + text[match.end(1):]
    with open(args.project_file, "w", encoding="utf-8", newline=NL) as handle:
        handle.write(text)
    if os.path.exists(args.state_file):
        state = load_json_file(args.state_file)
        state["packageVersion"] = new_version
        write_state(args.state_file, state)
    log("Version " + current + " -> " + new_version)
    print("new_version=" + new_version)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--state-file", default=".github/upstream-state.json")
    common.add_argument("--project-file", default="src/TechDetect/TechDetect.csproj")

    p_check = sub.add_parser("check", parents=[common])
    p_check.add_argument("--force", action="store_true")
    p_check.add_argument("--min-interval-days", type=int, default=7)
    p_check.set_defaults(func=cmd_check)

    p_merge = sub.add_parser("merge", parents=[common])
    p_merge.add_argument("--data-dir", default="src/TechDetect/data")
    p_merge.add_argument("--upstream-sha", default="")
    p_merge.set_defaults(func=cmd_merge)

    p_bump = sub.add_parser("bump", parents=[common])
    p_bump.set_defaults(func=cmd_bump)

    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
