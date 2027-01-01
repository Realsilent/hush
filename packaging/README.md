# Windows packaging

For a Spotify release, put the public PKCE client ID in the ignored file `spotify.public`. Never include a secret or a user token. Omit `-RequireSpotify` for an unregistered local build. Run these commands in PowerShell 7 at the repository root.

```powershell
./build.ps1 -Small -RequireSpotify
./packaging/Build-Installer.ps1 -Version 0.3.1.3
```

The second command uses the Windows .NET Framework MSBuild tasks. It verifies SHA-256 entries for the application manifest, icon, executable and engine, runs the payload self-test and creates a setup ZIP in `release`. The version directory and `hush.application` must stay together.

## Local testing

Extract the ZIP into a stable user-owned directory. Open `hush.application` to start the per-user ClickOnce install. A local build is unsigned and Windows may block it. Keep Windows security settings intact. Use the portable package if the local installation is blocked.

For a local upgrade, extract the next higher version into the same directory, keeping the previous version folder. Launch the installed Start menu entry. Background checks are scheduled daily and an available update takes effect on a later launch. The portable executable and older copy-based installs do not subscribe. To remove a ClickOnce installation use Windows Settings → Apps → Installed apps.

## Hosted release

A public release requires a stable HTTPS deployment location, a trusted code-signing certificate and review of the Spotify registration and redistribution terms. Use a dedicated clean release workspace. Do not package a developer's Spotify registration for public use.

```powershell
./packaging/Build-Installer.ps1 -Version 0.3.1.3 -Feed $deploymentUri -Thumbprint $certificateThumbprint
```

The URI must end in `/hush.application`. Keep certificate keys in the Windows signing store. The build signs the application manifest before generating the deployment manifest, then signs the deployment manifest. Keep the publisher identity stable. Each release must use a higher four-part version, including local builds. Increment the example version after the first build. Never replace a hosted version directory. Deploy the new directory before updating the stable manifest. Configure the web server to serve the .application file as `application/x-ms-application`, .manifest as `application/x-ms-manifest` and the payload files as binary downloads. The script performs no uploads. For example, with two locally built ZIPs, run `./tests/Check-Upgrade.ps1 -From 0.3.1.1 -To 0.3.1.3` to extract the files, check identity and scheduling, and run both executable self-tests. See [Microsoft’s ClickOnce deployment task documentation](https://learn.microsoft.com/en-us/visualstudio/msbuild/generatedeploymentmanifest-task?view=vs-2022).

Before distribution verify the signatures, clean installation, background upgrade and uninstall on a separate Windows profile. Inspect the upgrade using an older installed version and confirm that saved preferences and playlists persist. These steps require real deployment infrastructure and are outside the offline checks.
