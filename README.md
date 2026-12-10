# Guildsync Sync v0.1.0

Windows PowerShell uploader (5.1 or 7). No dependencies.

```powershell
$env:GUILDSYNC_TOKEN = 'same-secret-as-server'
.\GuildsyncSync.ps1 -WowPath 'E:\World of Warcraft' -Server 'https://guildsync.example.org'
```

Add -Once for a one-time upload. Use -IntervalSeconds to configure polling. Use HTTP only for localhost tests. No Lua execution occurs. The token is read from the environment, not written to the repo. Use Ctrl+C to stop.

Run /gs sync in WoW to generate the SavedVariables file. The uploader searches recursively under WowPath and checks changes every 10 seconds. Failed uploads are retried.

Server: https://github.com/Motrish/Guildsync_Server
Addon: https://github.com/Motrish/Guildsync_Addon
