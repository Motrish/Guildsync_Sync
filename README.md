# Guildwatch Desktop v0.3

Native Windows application using .NET 10 WinForms. The configured server is https://guildsync.motrish.de. No server passwords or WoW credentials are required.

## Installation
Download Guildsync.exe from the GitHub Actions build artifact. Extract the artifact before running the application. The self-contained win-x64 build does not require an installed .NET runtime.

Select the WoW _forever_ folder, enter a guild-specific gsu_ upload key from the server portal and save. Optionally install/update the addon using the GitHub button, even while WoW is running. The client polls SavedVariables every 15 seconds and retries on errors. Start with Windows and system tray settings are optional. The key is stored using Windows DPAPI for the current user.

## Optional Ginvite integration
Enable "Ginvite-Charakterdaten synchronisieren" and save. The client looks for GinviteGuildOS.lua inside each account's SavedVariables folder, parses tables as data (never executes Lua), selects the matching guild and exports only name, level, role and specialization using a separate endpoint. No raw file, bank history, personal settings, unrelated guild, or officer notes are uploaded. An ambiguous realm/guild match is skipped. Data is a cached directory, not an authoritative live roster.

The server shows the imported characters to guild owners by default. Owners may opt into visibility for authorized guild calendar visitors. The original calendar continues working if Ginvite is disabled or absent.

## Development
dotnet run --project tests/ImporterTests.csproj -c Release
dotnet publish src/Guildsync.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish

The legacy PowerShell uploader remains for compatibility and supports a guild-scoped key through GUILDSYNC_TOKEN.

Server: https://github.com/Motrish/Guildwatch_Server
Addon: https://github.com/Motrish/Guildwatch_Addon

## Recipe directory (0.3.1)
When Ginvite synchronization is enabled, known professions, skill/max skill, craftable item/spell pairs and itemless enchant spells are extracted from records.K and uploaded alongside character metadata. No extra addon or setup is necessary. A guild-specific recipe directory is available on the updated server. The game must write the updated Ginvite SavedVariables file on logout or reload. Each crafter's record timestamp is used independently to prevent older uploads overwriting newer records.

## Ginvite guild views (0.4.0)
Enable the separate additional Ginvite views checkbox to export allow-listed cached guild news, saved group plans, loot and wish items. The existing Ginvite checkbox must also be enabled. Only the authenticated guild is selected. Private profile settings, bank records, and raw Lua files are not uploaded. The server independently controls visibility for each section. Disabling the checkbox stops future uploads; use the guild settings to remove previously imported records if desired. This is a read-only web mirror, not a live replacement for the Ginvite addon.

## Automatic updates (0.5.0)

Install the new executable once from https://github.com/Motrish/Guildwatch_Sync/releases/latest (Guildsync.exe). Keep its name and store it in a writable folder owned by your Windows user. No administrator rights are needed. The existing settings and DPAPI-protected upload key are reused.

The client checks the latest tested GitHub release on startup and every five minutes while running. Client auto-updates are enabled by default, addon auto-updates are opt-in. The two checkboxes are persisted with Save. "Jetzt nach Updates suchen" checks the client immediately; the addon install/update button checks the addon regardless of its automatic setting. Manual and automatic addon updates can install while WoW is running. After updating an existing addon, use /reload in the game to load the updated Lua code. A full game restart may still be necessary for first-time installation or changes to the TOC/load structure, depending on the WoW client. SavedVariables are not modified by the updater. File replacement failures are reported and automatic updates retry on the next interval.

Every successful current-main push build publishes a GitHub Release with a commit-specific tag, monotonically increasing workflow run number and SHA-256 checksum. The client verifies the checksum before replacement and ignores older build numbers. Updates use fixed GitHub repository URLs; no upload key is sent to GitHub. The client verifies an independent RSA/SHA-256 approval signature before installing any release. Restrict write access to the repositories. The client starts a replacement process, waits for the old process to exit, backs up the old EXE as Guildsync.exe.previous, swaps the executable and restarts in the tray. Early startup failures attempt a rollback; failed commit IDs are suppressed in %LOCALAPPDATA%/Guildsync/update-failed.txt until a new build is available. Update errors are logged in update.log. The addon backup is under %LOCALAPPDATA%/Guildsync/addon-backups. Network failures are retried on the next interval. The automatic updater only runs while the Windows client is running; enable Windows autostart if desired. A successful CI smoke test checks build metadata and file replacement, not a live replacement of the user's running application.

## Rebranding
The visible product name is Guildwatch. The executable remains `Guildsync.exe` and the existing settings, DPAPI key, addon paths and updater metadata remain compatible. The GitHub update endpoints use the renamed repositories. Keep the existing server URL until the new domain is verified and deployed.

## Tray dashboard
Guildwatch opens as a frameless popup from its notification-area icon. Clicking outside or pressing Escape hides it without stopping sync; use the tray context menu or System tab to exit. The Overview lists guilds, realm identity, last successful upload in the current session, calendar counts and Ginvite status. Add or remove guild-specific upload keys on the Gilden tab and save. Existing single-key settings migrate automatically; additional keys use the same DPAPI protection. WoW folder and import options apply to all configured guilds, while each key has an isolated upload cache. Addon and System tabs contain installation, autostart and update options. The popup replaces the previous optional minimize-to-tray behavior.

The tray dashboard persists the last successful synchronization times and counts locally in `sync-history.json`, keyed by a hash of the DPAPI-protected configuration entry (no upload keys in the history). Cached timestamps remain visible across restarts but are not treated as a successful current connection check. The Windows executable smoke test also constructs the real popup and selects every tab without contacting the server.


## Mandatory signed updates (0.6)

Install the first hardened executable from a separately trusted source. Provision only the public key in `%LOCALAPPDATA%/Guildsync/update-public.pem` independently of GitHub. All manual/automatic update downloads require a valid signature that binds the repository, exact release tag, asset filename and SHA-256 digest. Missing signatures or missing trust keys stop installation. Existing installations and synchronization continue to work. The initial bootstrap and signing procedure is documented in the server README. No private signing material is stored on the client. A release must be independently approved and signed before the existing automatic update mechanism will install it.

NuGet vulnerability warnings, including transitive dependencies, are treated as errors by the security workflow. GitHub's additional dependency-review API returned HTTP 403, so the mandatory NuGet audit is used without that redundant API job.
