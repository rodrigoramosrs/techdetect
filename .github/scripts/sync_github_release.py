#!/usr/bin/env python3
"""Create or update the GitHub release for the package version.

Usage:
  python3 .github/scripts/sync_github_release.py VERSION PACKAGE [PACKAGE ...]

The GitHub REST API is used with GITHUB_TOKEN. Existing tags and releases are
reused; missing ones are created at the package commit.
"""
import argparse
import json
import os
import sys
import urllib.error
import urllib.parse
import urllib.request

API_BASE = "https://api.github.com"


def log(message):
    print(message, file=sys.stderr)


def request(path, token, method="GET", body=None):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {
        "Accept": "application/vnd.github+json",
        "Authorization": "Bearer " + token,
        "X-GitHub-Api-Version": "2022-11-28",
        "User-Agent": "techdetect-release-sync",
    }
    if data is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(API_BASE + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=120) as response:
            content = response.read()
            return response.status, json.loads(content) if content else None
    except urllib.error.HTTPError as error:
        if error.code == 404:
            return 404, None
        detail = error.read().decode("utf-8", errors="replace")
        raise RuntimeError(f"GitHub API {method} {path} failed ({error.code}): {detail}") from error


def sync_release(version, packages, token, repo, commit):
    tag = "v" + version
    quoted_repo = urllib.parse.quote(repo, safe="/")
    status, existing_tag = request(f"/repos/{quoted_repo}/git/ref/tags/{tag}", token)
    if status == 200:
        target = existing_tag["object"]
        if target["type"] == "tag":
            _, tag_object = request("/repos/" + quoted_repo + "/git/tags/" + target["sha"], token)
            target = tag_object["object"]
        if target["sha"] != commit:
            raise RuntimeError(f"Tag {tag} already points to {target['sha']}, not {commit}; refusing to move it")
        log(f"Tag {tag} already exists at {commit}")
    elif status == 404:
        status, _ = request(f"/repos/{quoted_repo}/git/refs", token, "POST", {"ref": "refs/tags/" + tag, "sha": commit})
        log(f"Created tag {tag} at {commit}")
    else:
        raise RuntimeError(f"Could not inspect tag {tag}")

    status, release = request(f"/repos/{quoted_repo}/releases/tags/{tag}", token)
    if status == 404:
        _, release = request(
            f"/repos/{quoted_repo}/releases",
            token,
            "POST",
            {"tag_name": tag, "target_commitish": commit, "name": f"TechDetect {version}", "body": f"TechDetect {version}"},
        )
        log(f"Created GitHub release {tag}")
    else:
        log(f"Reusing GitHub release {tag}")

    uploaded = {asset["name"] for asset in release.get("assets", [])}
    for package in packages:
        name = os.path.basename(package)
        if name in uploaded:
            log(f"Asset {name} already exists in {tag}; skipping")
            continue
        with open(package, "rb") as handle:
            data = handle.read()
        upload_url = release["upload_url"].split("{", 1)[0] + "?name=" + urllib.parse.quote(name)
        req = urllib.request.Request(
            upload_url,
            data=data,
            headers={
                "Authorization": "Bearer " + token,
                "Content-Type": "application/octet-stream",
                "User-Agent": "techdetect-release-sync",
            },
            method="POST",
        )
        with urllib.request.urlopen(req, timeout=120) as response:
            if response.status not in (200, 201):
                raise RuntimeError(f"Uploading {name} failed ({response.status})")
        log(f"Uploaded {name} to {tag}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("version")
    parser.add_argument("packages", nargs="+")
    parser.add_argument("--repo", default=os.environ.get("GITHUB_REPOSITORY", "rodrigoramosrs/techdetect"))
    parser.add_argument("--commit", default=os.environ.get("GITHUB_SHA", ""))
    args = parser.parse_args()
    token = os.environ.get("GITHUB_TOKEN", "")
    if not token or not args.commit:
        raise SystemExit("GITHUB_TOKEN and GITHUB_SHA are required")
    sync_release(args.version, args.packages, token, args.repo, args.commit)


if __name__ == "__main__":
    main()
