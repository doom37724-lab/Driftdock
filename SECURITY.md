# Security

Only the newest release of Driftdock gets security fixes. Please update first.

**Found a problem?** Please don't open a public issue. Go to the **Security** tab of this repository and click **Report a vulnerability**; only the maintainer can see it. Say what someone could do with it, how to repeat it, and your Driftdock and Windows versions. You should hear back within about a week.

## Good to know
- Driftdock runs without admin rights.
- It only goes online to ask GitHub for the newest version, when you press Check now or switch on the daily check.
- An update is downloaded only when you click, only from this repository's releases, and only run when its SHA-256 matches the one GitHub lists. That protects against a damaged or swapped download, not against someone breaking into the GitHub account.
- While the Windows taskbar is hidden, Driftdock also lets maximized windows use its strip. Nothing is saved in Windows' settings, and the guard gives the strip back.
- The list for instant search holds names, sizes and places of files, never what is in them. It is kept in your own user folder, and deleted when you switch it off or uninstall.
- To open its Start menu with the Windows key, Driftdock uses a Windows keyboard hook. It only tells the Windows key from other keys, keeps nothing, and is off while something is full screen. When "Open folders in Driftdock" is on, it also looks for Windows key + E; that E is the only key it ever holds back.
- The clipboard list is kept in memory only. Copies that a password manager marks as private are never kept.
