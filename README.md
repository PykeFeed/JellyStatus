<p align="center">
  <img src="JellyStatus_banner.png" alt="JellyStatus banner" width="100%">
</p>

# JellyStatus

Share Jellyfin activity through Discord's native Social SDK. JellyStatus runs inside Jellyfin. Each administrator supplies their own Discord application. No developer-hosted service is required.

This build has passed offline tests. Live Discord authorization, artwork delivery, Quick Connect and activity visibility still need testing in a running Jellyfin deployment. Use a test profile first.

## Why JellyStatus

- **Self-service without extra plugins.** Users manage their own profile on a built-in page, signing in with Jellyfin Quick Connect.
- **Hide whole libraries.** Each profile chooses which libraries never show on Discord.
- **Your own wording.** Templates control the details and state lines, with placeholders for title, year, series, episode, artist and more.
- **Fine-grained privacy.** Turn progress, paused activity, artwork and client name on or off separately, and exclude clients or devices.
- **Guided setup.** A step-by-step wizard, a dependency check and a 30-second test presence.

## Installation

JellyStatus needs Jellyfin 12.4. Install it from the plugin repository, or copy the release ZIP by hand.

### From the plugin repository (recommended)

1. In Jellyfin, open Dashboard → Plugins, then the repository settings, and add this repository URL:

       https://raw.githubusercontent.com/PykeFeed/JellyStatus/main/manifest.json

2. Find **JellyStatus** in the catalog and install it.
3. Restart Jellyfin.

If you copied JellyStatus in by hand before, stop Jellyfin and remove that folder from the plugins directory first.

### Manual installation

1. Download `JellyStatus-<version>.zip` from the [releases page](https://github.com/PykeFeed/JellyStatus/releases).
2. Stop Jellyfin. Create a JellyStatus folder in the Jellyfin plugins directory (the startup log shows where it is) and extract **all** the contents of the ZIP into it. Keep JellyStatus.dll, meta.json and the whole dependencies directory together. Without meta.json, Jellyfin tries to load the Windows SDK DLL as a plugin assembly and disables JellyStatus.
3. Start Jellyfin.

### After installing

Reload Jellyfin Web, open Dashboard → Plugins → JellyStatus and click **Check dependencies**. The SDK and its bundled runtime should report loaded. No extra system packages or Discord desktop client are required.

### Upgrading

Back up the Jellyfin data directory and ASP.NET Core Data Protection keys first. For a repository install, update JellyStatus from Dashboard → Plugins and restart. For a manual install, stop Jellyfin, move the old JellyStatus folder out of the plugins directory, and extract the new ZIP into a fresh folder.

### Platform support

The Linux x64 archive includes the four previously missing libraries (atomic, ALSA, PulseAudio and X11) and their complete non-core ELF dependency graph from Debian 12 amd64. The plugin loads these from its own directory, reusing libraries already mapped by the host, and never installs OS packages or sets global loader variables. It still requires a compatible glibc-based Jellyfin/.NET installation (tested on a minimal glibc 2.36 environment and Debian 13). Core system libraries, firmware, drivers, libc and the ELF loader are not shipped or replaced. Linux ARM64 and musl are not supported. The ZIP also carries the vendor runtime for macOS and Windows x64. Neither has been run on a real host.

## Administrator setup

Open the server's own Jellyfin Web interface. HTTP and HTTPS are both accepted. HTTPS is recommended: over plain HTTP, others on the same network can read Jellyfin sign-ins, so use it only on a network you trust. A private Tailscale HTTPS address can work. No public inbound port is required. Discord must also accept your redirect URL when you save it in the Developer Portal.

1. Use the wizard to open the Discord Developer Portal. Enable Discord Social SDK and OAuth2 Public Client for an eligible application. Enter the numeric application ID. Keep secrets and tokens private.
2. Copy the callback URL to OAuth2 redirects and save it exactly, including any server base path.
3. Choose a profile and click **Sign in with Discord**. Confirm the correct Discord account in the same browser within ten minutes. Check the status when redirected back.
4. Select the profile under **Profile preferences**. Set privacy options and save. **Test presence** sends a synthetic activity for up to 30 seconds, overriding ordinary activity temporarily. Test requires a linked profile with sharing enabled. Check Discord from a second account. If there is no playback afterward, the connection clears and then disconnects after the idle grace period.

## Let users manage themselves

On the same address registered above, enable Jellyfin Quick Connect and click **Enable self-service** after entering the application ID. Share the displayed server URL ending in /JellyStatus/Me with users who can already reach your server. This feature is off by default. Turning it off blocks self-service requests and leaves existing links active.

Each user opens the page, approves the Jellyfin Quick Connect code in their existing Jellyfin client, then clicks **Sign in with Discord**. Allow the new tab and return to the original tab after approval. The browser holds the Jellyfin access token in memory. Use **Sign out of this page** when finished, especially on a shared device. Keep Quick Connect codes private and avoid request query logging. The server determines the profile from Jellyfin's authenticated user claim. Users can only manage their own profile. Keep any reverse proxy configured to pass Authorization, cookies, Origin and the server base path.

## Playback, customization and privacy

- Movies and episodes are enabled by default. Music and Live TV are opt-in. Audio uses Discord Listening and Live TV uses Watching with channel or program metadata. Live streams omit the progress timeline. Discord controls final rendering.
- Select progress, pause visibility, artwork and client name independently. Exclusions use comma-separated client or device names with case-insensitive exact matching. For example, enter Infuse only if you want to suppress Infuse playback.
- Check libraries to hide. If any library is hidden, items without known membership are also suppressed, which can include Live TV. A library hidden by a profile is a user preference, not a parental control. The profile owner can change it through self-service. No library is excluded initially. Configure privacy before playback.
- Choose application name, state or details for the Discord status line. Templates support {title}, {name}, {year}, {series}, {episode}, {artist}, {album}, {channel}, {type}, {genre}, {client} and {status}. {genre} lists up to three genres. The defaults are {title} ({year}) and {status}; empty brackets and a repeated year are removed. For music try {artist} · {name}. App name replaces the Discord application name on the card, accepts the same fields and is off when empty. One pair of templates applies to all enabled media types per profile. The client placeholder needs the client-name toggle.
- Playback start, progress, stop and session-end events drive activity. An active unpaused session is preferred over paused sessions, then the most recent eligible session wins. Idle clients disconnect after 15 seconds. Stale sessions expire after two minutes. Seeking resets the running timeline. Normal playback assumes 1× speed. Updates are spaced at least two seconds apart.
- Artwork is optional. The plugin checks enabled remote metadata providers and passes selected public HTTPS image URLs to Discord. It can fall back to a series poster. Providers can receive media lookups. Local artwork, private URLs and query-bearing images are excluded. Results are cached for 30 minutes.
- Each account is stored separately using ASP.NET Data Protection. Old single-account storage migrates on startup. Keep the protection keys private and persistent. Unlink deletes that profile's credentials. Preferences remain in jellystatus.<user-id>.json for future use. Revoke the app in Discord Authorized Apps to invalidate authorization. Avoid logging callback query strings. Stop Jellyfin and remove the plugin folder to uninstall.

## Folder layout

    .github/ src/ check/ tools/   JellyStatus source (publish this)
    vendor/                       third-party files, private and git-ignored
      discord_social_sdk/         Discord Social SDK as downloaded
      other_dependencies/         prebuilt Linux x64 libraries and notices
    dist/, runtime/               build output, git-ignored

Build the plugin ZIP (.NET SDK 10 and Python 3.10+):

    python3 tools/build.py

Make a source-only ZIP to share (never zip the whole folder):

    python3 tools/source-zip.py

On Windows, use python instead of python3.

## Build and test

Use .NET SDK 10. The public source includes no Discord SDK binaries or credentials.

    dotnet build src -c Release
    dotnet run --project check -- --managed
    node check/ui.cjs
    node check/editor.cjs
    node check/quick.cjs

For native checks, build check in Debug and run tools/build.py, then copy runtime/dependencies into check/bin/Debug/net10.0/. Run dotnet run --project check --no-build. Tests use synthetic credentials without connecting to Discord.

For manual builds, copy src/bin/Release/net10.0/JellyStatus.dll into a plugin folder. Add the matching official Discord Social SDK library in its dependencies/discord_sdk subfolder, a meta.json containing "assemblies": ["JellyStatus.dll"] (copy it from a release ZIP), with notices beside the managed DLL. For Linux, use tools/bundle-linux.py with verified Debian 12 amd64 package files to stage the private runtime; see RELEASE.md. Users of the compiled release need none of these build tools.

| Host | SDK source |
|---|---|
| Linux x64 | lib/release/libdiscord_partner_sdk.so |
| macOS | lib/release/libdiscord_partner_sdk.dylib |
| Windows x64 | bin/release/discord_partner_sdk.dll |

The preview ZIP includes Linux x64, macOS and Windows x64 libraries. Only Linux ran native tests, including a minimal Debian 12 glibc root without the 28 bundled libraries installed. Version 1.0.0 also loaded on a Jellyfin 12.4 server on Ubuntu 24.04. See RELEASE.md in the source archive for catalog publishing.

## License

JellyStatus source code is licensed under the [GNU General Public License v3.0](LICENSE), with a [linking exception](LICENSE-EXCEPTION) for Discord's Social SDK. Bundled third-party libraries, including Discord's Social SDK, keep their own terms; see License-Notices.txt in the plugin ZIP.
