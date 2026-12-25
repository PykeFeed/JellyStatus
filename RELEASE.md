# Catalog release guide

The supplied manifest assumes PykeFeed/JellyStatus, branch main, tag v1.0.0 and the JellyStatus-1.0.0.zip built with it. It becomes usable only after the release asset and manifest are published. The manifest contains the real checksum for that exact archive. Do not rezip the asset without regenerating the manifest.

## First publication

1. Review Discord's Social SDK terms, eligibility and the included third-party notices. The source code is GPL-3.0 (see LICENSE); third-party libraries keep their own terms. Keep account data, native libraries and credentials out of Git. The source ZIP contains two hidden paths, .github and .gitignore. Preserve them when extracting.
2. Push the source to your chosen repository. The build workflow compiles the plugin and runs managed and browser simulations on pushes and pull requests without native SDK binaries.
3. When ready, attach the integrated ZIP and corresponding Linux dependency source ZIP to a release tagged v1.0.0. The catalog workflow runs when a non-prerelease is published. It downloads the asset, checks its structure, computes the MD5 required by Jellyfin and commits manifest.json to the default branch. It needs contents write permission and a branch allowing that commit. If you use branch protection, run the command below and submit the manifest through your normal review process. The workflow does not publish binaries itself.
4. After publishing both files, use Dashboard → Plugins → Repositories to add https://raw.githubusercontent.com/PykeFeed/JellyStatus/main/manifest.json with the appropriate owner, repository and branch. Select JellyStatus in the catalog, install and restart. For a manual-to-catalog migration, remove any duplicate manual installation while Jellyfin is stopped. Preserve your data directory.
5. Test using a clean Jellyfin instance before announcing the repository. Automatic update availability depends on Jellyfin’s update settings and a higher compatible version in the manifest.

## Third-party files

They live in vendor/, which is git-ignored. `python3 tools/build.py` stages them into runtime/, builds and packages. `python3 tools/source-zip.py` makes the source-only archive. After changing Linux package versions, rebuild with tools/bundle-linux.py and copy runtime/dependencies/other_dependencies into vendor/.

## Generate a catalog

Use Python 3.10 or later. From the source root, place the completed ZIP under dist and run the command with your repository slug.

    python3 tools/catalog.py --repo PykeFeed/JellyStatus

To package your own release, build src in Release, put License-Notices.txt at runtime/License-Notices.txt and the vendor runtime files in runtime/dependencies/discord_sdk. Run

    python3 tools/catalog.py --repo PykeFeed/JellyStatus --runtime runtime

This writes the flat ZIP in dist and updates manifest.json. The script requires the Linux x64 runtime and supports optional macOS and Windows runtimes. It writes meta.json so Jellyfin loads only JellyStatus.dll. It only includes known files. The tag and asset name derive from the project version. Bump Version before each new release. The catalog uses Jellyfin's four-part version and ABI fields. The checksum detects mismatched downloads and does not authenticate the publisher. Protect write access to the repository and releases.

## Linux runtime packaging (maintainers only)

The compiled ZIP must contain dependencies/other_dependencies/linux-x64/load-order.txt, packages.json,
sources.json, the listed ELF libraries and their copyright/license notices.
Never add glibc, the ELF loader or replace system libraries on a user's NAS.
Build from signed Debian 12 (bookworm and bookworm-security) APT indexes.
Use the versions in the release package inventory for reproducibility, or
refresh all dependencies and their corresponding sources together for a new release.
The package list for the current closure is:

    libatomic1 libasound2 libpulse0 libx11-6 libdbus-1-3 libxcb1
    libsndfile1 libx11-xcb1 libsystemd0 libasyncns0 libxau6 libxdmcp6
    libflac12 libvorbis0a libvorbisenc2 libopus0 libogg0 libmpg123-0
    libmp3lame0 libcap2 liblzma5 liblz4-1 libzstd1 libgcrypt20
    libgpg-error0 libbsd0 libmd0 gcc-12-base

Download verified amd64 .deb files to debs/ on a Debian 12 build machine. Exact binary versions and SHA-256 checksums for this build are in tools/linux-packages.json.
gcc-12-base supplies the libatomic copyright notice. The private bundle generator
reads ELF DT_NEEDED recursively, copies only the needed non-core libraries,
checks their glibc symbol requirements and records a dependency-first load order.

    python3 tools/bundle-linux.py --debs debs --runtime runtime

Copy tools/linux-sources.json into runtime/dependencies/other_dependencies/linux-x64/sources.json for
the exact package versions documented by this release. If package versions
change, regenerate the source index from signed APT metadata before publishing.
Include the matching source archive with the compiled binary release as a
separate asset (not required for installation):

    python3 tools/native-sources.py tools/linux-sources.json JellyStatus-1.0.0-linux-dependency-sources.zip

This obtains the original Debian source packages, including build and patch
metadata, and verifies their SHA-256 checksums. Preserve the bundled notices
and make corresponding source available in accordance with each license.
The unmodified shared objects are individually replaceable with compatible
builds. Do not impose restrictions on debugging permitted by their licenses.
Review Discord SDK eligibility and distribution terms separately.
A source-only Git push still compiles without SDK or system library binaries;
the compiled release is assembled by the maintainer.

## Automated release

`.github/workflows/release.yml` builds a draft release when a `v<version>` tag is pushed. It needs:

1. A private repository `JellyStatus-dependencies` holding `discord_social_sdk/` and `other_dependencies/`.
2. A read-only deploy key on that repository, with the private key saved as the `DEPS_DEPLOY_KEY` Actions secret here.

Then set the version in src/JellyStatus.csproj, commit, and run `git tag v1.0.0` and `git push origin main v1.0.0` with that version. Review the draft on the Releases page and publish it; catalog.yml then updates manifest.json.
