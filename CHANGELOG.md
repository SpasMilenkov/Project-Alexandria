# Changelog

Release notes for Alexandria, newest first. Each release's notes are its section here. Draft one
with `scripts/release/notes.sh add <version>`, edit it, and commit it before releasing.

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
