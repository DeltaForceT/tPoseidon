# Updates, versions and getting help

How tPoseidon is versioned, what happens to your data when you update, and where to get help.

tPoseidon left beta with version 1.0.0. That means the systems of the game are in place, updating from one version to the next is tested, and nothing I know of blocks normal play or loses data. It does not mean there are no bugs. When you find one, please report it.

tPoseidon is free software under the [GNU GPL v3 or later](../../LICENSE). Bug reports, suggestions and pull requests are welcome; see [CONTRIBUTING.md](../../CONTRIBUTING.md). Bring your own client: I don't ship it, and the project's spaces aren't the place to share it.

## Your data and updates

Everyone runs their own server, so there are no wipes. Your accounts and characters live in your database and stay there.

What can change is how that data is stored:

- When a new version needs database changes, the server applies them on start. `tposeidon start` warns you first and offers to make a backup. Take it. You can also run `tposeidon backup` any time. Backups use `pg_dump`, which comes with PostgreSQL.
- Save formats can change between versions. Once a newer version has touched your database, don't go back to an older one. If you need to roll back, restore the backup from before the update.
- Back up before every update and every now and then while you play.
- Unpacking a new version over the old one leaves `tposeidon.json`, `server-data/`, `backups/` and `log/` alone, and your database lives in PostgreSQL, outside the folder. If a setting gets renamed or removed, the release notes say so.

If you prefer a window, `tposeidon-panel` (`tposeidon-panel.cmd` on Windows) opens the control panel. It runs the same setup, start, stop and backup as the commands, and shows each server's log.

To update:

1. `tposeidon stop`
2. `tposeidon backup`
3. Run the new installer and choose your folder, or unpack the new release over it.
4. `tposeidon start`

Or let the panel do all of it: click **Update now** when it tells you about a new release. See [Updating tPoseidon](../install/updating.md).

## Version numbers

They look like `MAJOR.MINOR.PATCH`, for example `1.0.0`. The beta releases before it were numbered `0.MINOR.PATCH-beta`. A higher number is a newer release, and a release that changes the database says so at the top of its notes.

You'll find the version in `tposeidon status`, the control panel's title bar and the release file name. Put it in every bug report.

## Known issues

Every release has a Known issues list in its notes, and there's a pinned thread on the forum. Issues on GitHub with the `known-issue` label are the same list. Have a look before you report something.

For now, expect:

- a few systems that still need testing ([SYSTEMS.md](SYSTEMS.md) says which);
- text, positions or timings that don't quite match the original yet;
- Windows and Linux x64 packages; there is no macOS package yet, because I have not been able to test it;
- if the client closes right after Play or shows `?????` for names, check **Client language** in the panel (the arrow beside **Play**, or **Tools**, **Translation studio**) and the panel log line that starts with "Client mode": it says which of `data/libconfig.dat` and `data/libconfig_eng.dat` the client and the servers use. From 0.75 you only need one of the two files.

## How fixes reach you

A bug gets reported, I confirm it and label it, the fix goes in, and the next release notes list it with the issue number. Fix-only releases bump PATCH and go straight over the previous version. Releases with database changes bump MINOR and say so at the top of the notes, so back up before those.

Security fixes can come out on their own at any time. Only the latest version gets fixes.

## Where to get help

| You want to | Go to |
|---|---|
| ask a question or get setup help | the forum, or GitHub Discussions |
| report a bug | the Bug report form on GitHub, or the forum with [the template](forum-bug-report-template.md) |
| suggest something | the Feature request form on GitHub |
| report a security problem | privately, see [SECURITY.md](../../SECURITY.md) |

[How to report a bug](how-to-report-a-bug.md) explains where the logs are and what to send. Everyone follows the [Code of Conduct](../../CODE_OF_CONDUCT.md).
