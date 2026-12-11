# Guildsync Desktop v0.3

Native Windows application using .NET 10 WinForms. The configured server is https://guildsync.motrish.de. No server passwords or WoW credentials are required.

## Installation
Download Guildsync.exe from the GitHub Actions build artifact. Extract the artifact before running the application. The self-contained win-x64 build does not require an installed .NET runtime.

Select the WoW _forever_ folder, enter a guild-specific gsu_ upload key from the server portal and save. Optionally install/update the addon using the GitHub button while WoW is closed. The client polls SavedVariables every 15 seconds and retries on errors. Start with Windows and system tray settings are optional. The key is stored using Windows DPAPI for the current user.

## Optional Ginvite integration
Enable "Ginvite-Charakterdaten synchronisieren" and save. The client looks for GinviteGuildOS.lua inside each account's SavedVariables folder, parses tables as data (never executes Lua), selects the matching guild and exports only name, level, role and specialization using a separate endpoint. No raw file, bank history, personal settings, unrelated guild, or officer notes are uploaded. An ambiguous realm/guild match is skipped. Data is a cached directory, not an authoritative live roster.

The server shows the imported characters to guild owners by default. Owners may opt into visibility for authorized guild calendar visitors. The original calendar continues working if Ginvite is disabled or absent.

## Development
dotnet run --project tests/ImporterTests.csproj -c Release
dotnet publish src/Guildsync.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish

The legacy PowerShell uploader remains for compatibility and supports a guild-scoped key through GUILDSYNC_TOKEN.

Server: https://github.com/Motrish/Guildsync_Server
Addon: https://github.com/Motrish/Guildsync_Addon

## Recipe directory (0.3.1)
When Ginvite synchronization is enabled, known professions, skill/max skill, craftable item/spell pairs and itemless enchant spells are extracted from records.K and uploaded alongside character metadata. No extra addon or setup is necessary. A guild-specific recipe directory is available on the updated server. The game must write the updated Ginvite SavedVariables file on logout or reload. Each crafter's record timestamp is used independently to prevent older uploads overwriting newer records.

## Ginvite guild views (0.4.0)
Enable the separate additional Ginvite views checkbox to export allow-listed cached guild news, join dates, achievement records, saved group plans, loot, wish items and latest observed member data. The existing Ginvite checkbox must also be enabled. Only the authenticated guild is selected. Private profile settings, bank records, and raw Lua files are not uploaded. The server independently controls visibility for each section. Disabling the checkbox stops future uploads; use the guild settings to remove previously imported records if desired. This is a read-only web mirror, not a live replacement for the Ginvite addon.
