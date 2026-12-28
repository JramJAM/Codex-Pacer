# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause
"""Exercise release gates with in-memory GitHub responses and no credentials."""

import hashlib
import json
import os
import unittest
from unittest.mock import patch

ENV = dict(GITHUB_SHA="a" * 40, GITHUB_REF_NAME="20240229", GITHUB_REF_TYPE="tag",
           GITHUB_EVENT_NAME="push", GITHUB_REPOSITORY="JramJAM/Codex-Pacer", DRAFT_ID="42")
with patch.dict(os.environ, ENV):
    import release


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.dict(os.environ, ENV, clear=True))
        self.command = self.enterContext(patch("release.subprocess.check_output"))
        self.gh = self.enterContext(patch("release.gh"))
        self.api = self.enterContext(patch("release.api"))
        self.repo = dict(id=1496782545, full_name=release.REPO, default_branch="main",
                         visibility="public", private=False)
        self.assets = [dict(id=i, name=name, label=name, state="uploaded",
                            digest="sha256:" + hashlib.sha256(b"package").hexdigest())
                       for i, name in enumerate(sorted(release.FILES))]
        self.draft = dict(draft=True, tag_name=release.TAG, name=release.TAG,
                          target_commitish=release.SHA, body=release.NOTES, assets=self.assets)

    def test_ref(self):
        self.api.return_value = {"sha": release.SHA}
        self.gh.return_value = json.dumps(self.repo)
        release.verify_ref()
        for visibility in ("private", "internal", None):
            self.gh.return_value = json.dumps(dict(self.repo, visibility=visibility))
            with self.assertRaises(ValueError):
                release.verify_ref()
        self.gh.return_value = json.dumps(self.repo)
        self.api.side_effect = [{"sha": release.SHA}, {"sha": "b" * 40}]
        with self.assertRaises(ValueError):
            release.verify_ref()

    @patch("release.check_source")
    def test_existing_release(self, source):
        self.api.return_value = [[self.draft]]
        with self.assertRaises(ValueError):
            release.draft()
        self.api.assert_called_once()

    def test_upload_by_draft_id(self):
        self.api.return_value = self.draft
        with patch("release.Path.is_file", side_effect=[True, False]), \
                patch("release.Path.read_bytes", return_value=b"package"):
            release.upload()
        self.assertIn("/releases/42/assets?", self.gh.call_args.args[0])

    def test_incomplete_or_changed_draft(self):
        for change in (dict(assets=self.assets[:1]), dict(draft=False), dict(body="changed")):
            self.api.return_value = dict(self.draft, **change)
            with self.assertRaises(ValueError):
                release.publish()
        self.gh.assert_not_called()

    def test_corrupt_download_blocks_publication(self):
        self.api.return_value = self.draft
        self.gh.return_value = b"corrupt"
        with self.assertRaises(ValueError):
            release.publish()
        self.api.assert_called_once_with("releases/42")

    @patch("release.verify_ref")
    def test_publish_pair(self, verify):
        self.api.return_value = self.draft
        self.gh.return_value = self.command.return_value = b"package"
        release.publish()
        verify.assert_called_once()
        self.assertIn("draft=false", self.api.call_args.args)
        self.assertEqual(self.command.call_count, 2)


if __name__ == "__main__":
    unittest.main()
