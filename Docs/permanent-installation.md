# Permanent Alexandria installation

Status as of 2026-12-10.

The Builder installation that earlier versions of this file described is gone. It was migrated
on 2026-10-12 into `~/alexandria/{settings,source,installer}` as project `alexandria-72d4c2f3b65f`.
Those folders, its native installer bundle and its named volumes no longer exist on the
maintainer's machine. The 2026-10-12 entries in the [installer release notes](installer-release-notes.md)
describe it as it was.

## The maintainer's server

The server now runs the reference stack from the main checkout, not a Builder installation.

| Item | Value |
| --- | --- |
| Compose project | `alexandria-local` |
| Compose file | `docker-compose.local.yml` at the source root |
| Settings | `.env`, `garage.local.toml`, `init-output/`, `rabbitmq/` and `nginx/certs/` beside it |
| Application | `https://192.168.0.106` (ports 80 and 443) |

Its container names are fixed, so only one copy can run on a machine. Builder installations use
per-project names and can run beside it on another HTTPS port.

Day-to-day commands are in [troubleshooting](src/content/docs/operations/troubleshooting.mdx).
Backups of this stack follow the reference-stack notes in
[backup and restore](src/content/docs/operations/backup-and-restore.mdx).

## Builder installations elsewhere

The first Builder installation on someone else's machine was made on 2026-12-10, on Arch Linux,
from main at `ee6e8244`. There is no published download, so it was shipped by hand:

- A native bundle published as [the Builder README](../Builder/README.md) describes. The
  `ubuntu.24.04-x64` build needs glibc 2.38 or newer and the system's OpenSSL 3, and runs on Arch.
- The source as a git checkout of the same commit. The bundle carries the Compose templates, so a
  bundle and a checkout from different commits generate files that do not match the source.
- `Builder/Builder.Tests/Terminal/run_published_smoke.py` checks a bundle before it is sent:
  that it is native, that its templates match the source, and that every setup screen works.
  With `--deploy` it also installs into a throwaway settings folder.

That installation needed the Docker Buildx plugin (`docker-buildx` on Arch), and the images that
are not built from source had to be downloaded before the services could start. Both are
covered by Builder changes made the same day.

For moving an installation, use the [relocation procedure](../scripts/installer/README.md).
