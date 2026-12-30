# Changelog

Release notes for Alexandria, newest first. Each release's notes are its section here. Draft one
with `scripts/release/notes.sh add <version>`, edit it, and commit it before releasing.

## 0.3.0 - 2026-12-30

A new Trash page that puts things back where they were, search inside playlists, and your
favorite pages pinned to the sidebar.

- **Updating from 0.2.0:** start the Builder and choose "Update Alexandria", or run
  `./Builder --update`. It downloads this release itself.
- **Update Parchment too.** Parchment 0.3.0 can't restore from the trash on this version. 0.4.0 can.
- **Some folders and genres change by themselves.** Folders in Home that share a name get a number,
  as in `Ideas (2)`, and songs in seven subgenres move to a genre that fits them better.

### Files and trash

- The Trash page has one row for each thing you deleted, with where it was, its size and the days
  left. Open a deleted folder to restore only a part of it.
- A folder comes back with everything that was deleted together with it, and the message says where
  things went.
- A moved, copied or restored item gets a number when its name is in use, and the message says so.
  Undoing a move gives the old name back.
- Uploading a folder that already exists merges the two and skips files that have not changed.
- A file opened from the search is selected in its folder. Deleted results open in the trash.
- Open a folder's automation rules from its right-click menu.

### Music and video

- Search inside a playlist by title, artist, album or lyrics.
- Keep favorite playlists on top. The page remembers its filters.
- Songs in the trash stay in their playlists, greyed out, until you restore them.
- Edit a song's title, artist and album from its right-click menu.
- The playback history is grouped by day and shows everything on one line. Press a cover to play it.
- Conversions moved from the sidebar to a button on the Music and Videos pages. Failed files come
  first and say what went wrong.
- Turn the mouse wheel over the volume control to change the level.
- The yearly Wrapped is finished on January 13 instead of January 1, so listens that reach the
  server late still count. For 2026 this only works if you update before January 1. The stats page
  says when it is ready.

### Sidebar and administration

- Pin pages to the top of the sidebar and drag them into order. Pins are saved to your account.
- Administrators can lift a restriction before it ends.
- System vitals and conversions refresh by themselves, as their pages already claimed.
- Weeks start on Monday in every calendar.

### Fixes

- Uploading a normal file over an encrypted one is refused. It used to replace the encrypted file
  with a readable one, without a warning.
- Making a deleted version the active one restores it. The cleanup after 30 days could remove its
  content while the file was still in use.
- That cleanup also deletes previews, covers and stream files, which used to stay in storage.
- Deleting an account ends its share links.
- Move, download and delete in a folder's details act on that folder, not on what is selected.
- Editing a playlist no longer removes its cover.
- Audio analysis works on very short songs, such as album intros. For ones that failed before, use
  "Requeue all" on the Audio analysis page, under System vitals.
- One file with two dots in its name, like `Wait... What.mp3`, no longer stops a folder upload.
- Encrypting several large files at once needs much less memory.
- Files waiting in a running upload can be removed, and their password can no longer change halfway.
- New folders show up in the Move and Copy dialogs right away.

### API changes

For anyone with their own client:

- `POST /files/restore` and `POST /directories/restore` are gone. `POST /trash/restore` takes files
  and folders in one request, and `GET /trash` lists what can be restored.
- Moving and copying answer with the items that got another name.
- Renaming a file to a name that is in use, and uploading a normal file over an encrypted one, are
  refused with a 409. Batch uploads report the second one in the file's own result.

**Full Changelog**: https://github.com/SpasMilenkov/Project-Alexandria/compare/v0.2.0...v0.3.0

## 0.2.0 - 2026-12-23

The Builder can now update Alexandria, and goes back by itself if an update fails.

- **Updating from 0.1.0:** download this release's archive, unpack it on the machine that runs
  Alexandria and start `./Builder --update`. From 0.2.0 on, the Builder finds new versions itself.
- **Let running work finish first.** Transcodes, lyrics and other jobs still waiting in the queue
  can be lost in this one update. Your files and the database are kept.
- New: a floating video window, adding whole folders to playlists, clearer Grafana dashboards
  and alerts when something breaks.

### Installer and updates

- `Builder --update` backs the database up, builds the new version while the old one keeps running,
  and puts the old version and its data back if anything fails before the new one is open.
- The welcome screen says when a new version is out, and can download it. The check can be switched
  off, and nothing is ever installed on its own.
- The release archive now carries the source, so an update needs no checkout.
- The Builder uses the width of large windows, copies text you drag over, and redraws only what
  changed, so typing no longer lags.

### Music and video

- Videos keep playing in a floating window when you leave the Videos page.
- The audio mini player is redesigned, and seeking happens once, when you let go of the bar.
- Add files, whole folders and songs from the library to playlists.
- Music listened to offline in the companion app counts in the listening stats.
- Large uploads no longer make audio analysis fail while files wait their turn.

### Monitoring and administration

- Grafana has four clearer pages: Overview, Background jobs, Performance, and Errors and logs.
- Grafana warns about stopped services, a full disk, failing database backups, work no worker picks
  up and constant disk writes. To get messages, add a contact point in Grafana.
- Monitoring writes much less to the disk, and RabbitMQ's health check uses far less CPU.
- The monitoring page lists the files whose audio analysis failed. "Requeue all" takes each file
  that is still failed once.
- The last administrator can't be demoted, restricted or deleted any more.

### Fixes

- The explorer no longer hides the last page of a folder.
- Tab icons follow their color settings again.
- Postgres no longer restarts its connections when the backup container is gone, and powering off
  no longer runs into its one-minute stop limit.
- Long database migrations get the time they need.
- .NET, nginx, RabbitMQ, Grafana, Prometheus, Loki, Alloy, Alpine and the web app's packages are
  updated, including security fixes.

### API changes

For anyone with their own client:

- All lists count pages from 1 and answer page 0 with a 400.
- File search, stream history and transpilation jobs take `page` instead of `currentPage`.
- `/monitoring/uptime`, `/storage/available` and `/files/{id}/preview` are gone. Previews are still
  there for each file version.

**Full Changelog**: https://github.com/SpasMilenkov/Project-Alexandria/compare/v0.1.0...v0.2.0

## 0.1.0

The first tagged release of Alexandria, and the first Builder you can download instead of
compiling it yourself.

- The Builder comes as a native executable for Linux x86-64 with glibc 2.39 or newer, such as
  Ubuntu 24.04. It needs Docker, but no .NET runtime.
- A downloaded Builder installs from a source checkout of the same version
  (`git clone --branch v0.1.0`) and refuses any other version, so its templates always match
  the code it builds.
- The images are still built from that checkout on your machine.
