#!/usr/bin/env python3
import importlib.util
import pathlib
import tempfile
import unittest
from unittest import mock

SCRIPT = pathlib.Path(__file__).with_name("sync_github_release.py")
SPEC = importlib.util.spec_from_file_location("sync_github_release", SCRIPT)
release_sync = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(release_sync)


class FakeResponse:
    def __init__(self, status):
        self.status = status

    def __enter__(self):
        return self

    def __exit__(self, *args):
        return False


class SyncGithubReleaseTests(unittest.TestCase):
    def setUp(self):
        self.tempdir = tempfile.TemporaryDirectory()
        self.package = pathlib.Path(self.tempdir.name) / "TechDetect.1.2.3.nupkg"
        self.package.write_bytes(b"package")

    def tearDown(self):
        self.tempdir.cleanup()

    def test_creates_missing_tag_release_and_uploads_package(self):
        release = {"id": 10, "upload_url": "https://uploads.github.test/release{?name,label}"}
        with mock.patch.object(
            release_sync,
            "request",
            side_effect=[(404, None), (201, {}), (404, None), (201, release)],
        ) as request, mock.patch.object(
            release_sync.urllib.request, "urlopen", return_value=FakeResponse(201)
        ) as upload:
            release_sync.sync_release("1.2.3", [str(self.package)], "token", "owner/repo", "abc123")

        self.assertEqual(request.call_args_list[0].args[0], "/repos/owner/repo/git/ref/tags/v1.2.3")
        self.assertEqual(request.call_args_list[1].args[2], "POST")
        self.assertEqual(
            request.call_args_list[1].args[3],
            {"ref": "refs/tags/v1.2.3", "sha": "abc123"},
        )
        self.assertEqual(request.call_args_list[3].args[3]["target_commitish"], "abc123")
        upload_request = upload.call_args.args[0]
        self.assertEqual(
            upload_request.full_url,
            "https://uploads.github.test/release?name=TechDetect.1.2.3.nupkg",
        )
        self.assertEqual(upload_request.data, b"package")

    def test_reuses_existing_tag_release_and_asset(self):
        tag = {"object": {"type": "commit", "sha": "abc123"}}
        release = {
            "id": 10,
            "upload_url": "https://uploads.github.test/release{?name,label}",
            "assets": [{"name": self.package.name, "id": 20}],
        }
        with mock.patch.object(
            release_sync, "request", side_effect=[(200, tag), (200, release)]
        ) as request, mock.patch.object(release_sync.urllib.request, "urlopen") as upload:
            release_sync.sync_release("1.2.3", [str(self.package)], "token", "owner/repo", "abc123")

        self.assertEqual(request.call_count, 2)
        upload.assert_not_called()

    def test_refuses_to_move_existing_tag(self):
        tag = {"object": {"type": "commit", "sha": "different"}}
        with mock.patch.object(release_sync, "request", return_value=(200, tag)) as request:
            with self.assertRaisesRegex(RuntimeError, "refusing to move it"):
                release_sync.sync_release("1.2.3", [str(self.package)], "token", "owner/repo", "abc123")
        request.assert_called_once()

    def test_resolves_annotated_tag_before_comparing_commit(self):
        tag = {"object": {"type": "tag", "sha": "tag-object"}}
        tag_object = {"object": {"type": "commit", "sha": "abc123"}}
        release = {
            "id": 10,
            "upload_url": "https://uploads.github.test/release{?name,label}",
            "assets": [{"name": self.package.name, "id": 20}],
        }
        with mock.patch.object(
            release_sync,
            "request",
            side_effect=[(200, tag), (200, tag_object), (200, release)],
        ), mock.patch.object(release_sync.urllib.request, "urlopen") as upload:
            release_sync.sync_release("1.2.3", [str(self.package)], "token", "owner/repo", "abc123")
        upload.assert_not_called()


if __name__ == "__main__":
    unittest.main()
