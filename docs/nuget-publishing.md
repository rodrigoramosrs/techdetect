# Publishing TechDetect to NuGet

**English** · [Português (Brasil)](nuget-publishing.pt-BR.md)

Status (verified in the browser on 2026-12-16):

- `TechDetect` **1.0.0 was uploaded on 2026-12-16** via the nuget.org upload page (validation passed; **indexed and available for restore**, verified via the flat-container API on 2026-12-16). Package page: https://www.nuget.org/packages/TechDetect
- The sibling package `WafSight` (same account `rodrigoramosrs`) is live on nuget.org, published by CI with OIDC trusted publishing - this setup mirrors it.
- The package itself is ready: metadata (license expression MIT, README, tags, repository), `dotnet pack` verified, symbols package generated.

## What is already configured in this repo

- `.github/workflows/publish-nuget.yml` runs on push to `main` (or manually via `workflow_dispatch`): it packs `src/TechDetect/TechDetect.csproj`, exchanges a short-lived OIDC token for a temporary NuGet API key (`NuGet/login@v1`, `id-token: write` permission, user from the `NUGET_USER` repo variable = `rodrigoramosrs`), pushes to nuget.org and to GitHub Packages (`--skip-duplicate`).
- No long-lived API key is stored anywhere.
- Trusted Publishing policy created on nuget.org on 2026-12-16 (owner `rodrigoramosrs`, repository `techdetect`, workflow `publish-nuget.yml`, glob `*`, push-new-packages scope). It starts in a 7-day activation window and becomes permanent after the first successful CI publish - use the "Activate for 7 days" button on the Trusted Publishing page if the window expires before that.

## Remaining manual steps (account side, one time)

### 1. GitHub Billing & plans

Until the account spending limit / payment method is sorted, GitHub Actions jobs do not start at all. The failure annotation reads: "The job was not started because recent account payments have failed or your spending limit needs to be increased." Fix it in GitHub Settings -> Billing and plans, then re-run the workflow.

### 2. Trusted Publishing policy on nuget.org

1. Open https://www.nuget.org and sign in (Sign in with Microsoft).
2. Click your username (top right) and choose **Trusted Publishing**.
3. Add a new policy with exactly these values:
   - **Repository Owner:** `rodrigoramosrs`
   - **Repository:** `techdetect`
   - **Workflow File:** `publish-nuget.yml` (file name only, without the `.github/workflows/` path)
   - **Environment:** leave empty (the workflow does not use GitHub environments)
4. Owner of the policy: yourself (`rodrigoramosrs`).

Private-repo note: a policy created for a private GitHub repository starts **temporarily active for 7 days**. Publish once within that window and it becomes permanently active; if the window expires, just restart it from the same page.

### 3. Trigger the first publish

Push to `main`, or run manually:

```bash
gh workflow run publish-nuget.yml -R rodrigoramosrs/techdetect
```

### 4. Verify

- Package page: `https://www.nuget.org/packages/TechDetect`
- Install in a test project: `dotnet add package TechDetect`

## GitHub Packages feed

The same workflow also pushes to `https://nuget.pkg.github.com/rodrigoramosrs/index.json`. Consuming from that feed requires a GitHub PAT with `read:packages`:

```xml
<packageSources>
  <add key="github" value="https://nuget.pkg.github.com/rodrigoramosrs/index.json" />
</packageSources>
<packageSourceCredentials>
  <github>
    <add key="Username" value="rodrigoramosrs" />
    <add key="ClearTextPassword" value="%GITHUB_PAT%" />
  </github>
</packageSourceCredentials>
```

Set the `GITHUB_PAT` environment variable locally; never commit the token itself.

## New releases

Bump `<Version>` in `src/TechDetect/TechDetect.csproj` and push to `main`. `--skip-duplicate` makes re-runs of the same version safe (no error, no overwrite). After both package feeds publish successfully, the same workflow creates `v<Version>` and a GitHub release with the `.nupkg` attached. Existing tags, releases and assets are reused; an existing tag pointing at another commit stops the run instead of being moved.

### Scheduled catalog updates

`publish-nuget.yml` also runs weekly (`schedule: '0 6 * * 1'`, Mondays 06:00 UTC). On scheduled/manual runs only, it checks the public `enthec/webappanalyzer` catalog against `.github/upstream-state.json` (via `.github/scripts/update_technologies.py`): a merge happens at most once every 7 days and only when the catalog content actually changes. The same runs also move every NuGet PackageReference to its latest stable version. Publishing on a schedule happens only when something actually changed - catalog data, a dependency of the published library, or the resulting package version. On a real change it merges `technologies.json`/`categories.json`/`groups.json`, updates dependencies, runs build+test, bumps the patch version, commits as `github-actions[bot]`, and packs/publishes that new version in the same run under this same Trusted Publishing policy. When the `CSC_LINK`/`CSC_KEY_PASSWORD` repo secrets are set, the published `TechDetect.dll` is Authenticode-signed (osslsigncode) before packing; without them the package is built unsigned. Weeks with no upstream change exit right after the check step, without packing or publishing. A manual dispatch with `force_update` bypasses the 7-day guard.

Reference: https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing
