# Alexandria Builder

Builder is the interactive source-based installer for a private LAN. The initial deployment target is **Ubuntu 24.04 x64 (glibc)** with a local Docker engine and the `docker compose` plugin. Other Linux distributions, Windows, macOS and ARM are not claimed as supported. A remote Docker daemon cannot use the installer's local source/settings mounts.

The native executable has completed fresh core and maximal Effnet/MAEST installations from clean source on the Ubuntu 24.04 x64 host. All 11 source images built successfully. The maintainer confirmed PC/Android file transfer, streaming, encryption, previews and Grafana metrics, and accepts manual client trust of automatically generated certificates. The preview has a deferred Loki log-ingestion failure despite passing readiness. P6 delivery is still open; see the [handoff status and limits](../Docs/installer-release-notes.md). Images are still built from source; there is no image-registry release yet.

## Download a release

Each [GitHub release](https://github.com/SpasMilenkov/Project-Alexandria/releases) carries `alexandria-builder-<version>-linux-x64.tar.gz`: the native `Builder` with its `Templates` folder and the `Source` it updates installations from, for x86-64 with glibc 2.39 or newer and no .NET runtime. `SHA256SUMS` covers it, and `release-manifest.json` names the version, its commit, the page with its changes and the archive's checksum. The Builder reads that manifest to find a newer version when its welcome screen opens, unless that is switched off.

For a new installation, a released Builder builds only from a source checkout of its own version, since its templates have to match the code the images are built from:

```bash
git clone --branch v0.1.0 https://github.com/SpasMilenkov/Project-Alexandria.git alexandria
tar -xzf alexandria-builder-0.1.0-linux-x64.tar.gz
./alexandria-builder-0.1.0-linux-x64/Builder
```

The summary refuses a source folder whose `VERSION` file names another version, or whose git commit differs from the one the Builder was built from, and prints the `git checkout` that fixes it. It also refuses a git checkout whose commit it cannot read, such as one in git's reftable format, and prints the command that converts it. A source download without git is compared by `VERSION` alone, and uncommitted edits are not detected. `Builder --version` prints the version and that commit. A Builder run from a checkout (`dotnet run`) reports `<version>-dev` and uses whatever the checkout holds.

`sha256sum --check --ignore-missing SHA256SUMS` shows that a download is intact. The checksums sit next to the archive, so they cannot show who built it. For that, the archive, the manifest and `SHA256SUMS` each carry a GitHub build attestation, which a recent, signed-in [GitHub CLI](https://cli.github.com) can check. This is optional; nothing in the installation needs it:

```bash
gh attestation verify alexandria-builder-0.1.0-linux-x64.tar.gz \
  --repo SpasMilenkov/Project-Alexandria --source-ref refs/heads/main
```

## Run from source

From the complete repository checkout, with the .NET 10 SDK and the project's existing restored dependencies:

```bash
dotnet run --project 'Builder/Builder.csproj' --no-restore
```

Keep the whole checkout: Builder's project links `Backend/Alexandria.Common/Auth/AccountValidationRules.cs`, uses `Builder/Directory.Packages.props`, and needs the source assets for Docker builds and runtime bind mounts. Copying only `Builder.csproj` is insufficient. The installer checks prerequisites but does not install tools or clone source.

The wizard asks for separate source and installation settings folders, six feature toggles plus Off/Effnet/MAEST, storage capacity, one HTTPS address, certificates and an administrator account. Uploaded files/database state live in Docker-managed named volumes, outside the settings folder. Select that same settings folder on rerun to preserve the project's credentials, volumes and trust identity.

From about 150 terminal columns, pages use two columns: lists show the details of the selected item beside them, and an install or update shows how far each image is. Narrower windows show the same in one column.

Drag over text in the main pane to copy it; wrapped paths, commands and log lines come out as one line. The copy goes through the terminal (OSC 52), so it also works over SSH, but some terminals do not accept it. Hold Shift while dragging to use the terminal's own selection instead.

Preselect an established installation explicitly, including when launching from another folder:

```bash
dotnet run --project 'Builder/Builder.csproj' --no-restore -- --settings '/absolute/settings/folder'
# Native bundle:
'/absolute/installer/Builder' --settings '/absolute/settings/folder'
```

The saved source folder is preselected too. Normal inspection and review still precede any
deployment. For a directory move, follow the [relocation procedure](../scripts/installer/README.md);
Docker container mounts and ownership labels must migrate with the settings.

Audio analysis defaults to verified **existing** model files. The Audio models screen also offers an explicit **Download missing or corrupt models (HTTPS)** choice. It reuses verified local assets, downloads only required replacements from `essentia.upf.edu`, and verifies pinned sizes/SHA-256 before atomic promotion. Transfers begin during installation after the summary, support cancellation/retry, and need no Python or new host dependencies. The choice is saved for repair and can be changed back to offline. Off skips model preparation entirely. Effnet needs 17 assets totaling 24,056,930 bytes; MAEST needs 17 totaling 370,003,909 bytes, including shared Effnet embeddings/mood heads. Image builds may need registry/package-repository access unless all dependencies are already cached; lyrics lookup requires outbound HTTPS to `lrclib.net`.

## Building and releasing the native executable

`scripts/release/builder.sh` builds the archive with the same steps as CI, into `dist/`. CI pins an exact .NET SDK in the workflow, which needs raising for .NET security releases; a local build uses the installed one. It needs the .NET 10 SDK and gcc, and restores the native compiler packs for `linux-x64` from NuGet. Without `--release` it makes a test build named `<version>-test.<commit>`. It checks that the result is a native executable with no missing libraries, that `--version` reports the expected version and commit, and that exactly the tracked templates ship. A release also has to carry exactly the tracked source. A test build packages uncommitted and untracked files too, apart from `backups/` and what git ignores, such as the files of an installation in the checkout, so look at `Source` before sharing one. The binary needs at least the glibc of the machine that built it.

The version is the repository's `VERSION` file, shared by everything Alexandria releases. To release:

1. Raise `VERSION`, run `scripts/release/notes.sh add <version>`, edit the new `CHANGELOG.md` section and commit both on `main`.
2. Start the **Builder release** workflow on `main` with **release** ticked. It runs the Builder tests, builds through the script, tags the built commit `v<version>`, and publishes the release with the archive, `release-manifest.json`, `SHA256SUMS` and the changelog section as notes. It refuses a version that is already tagged.

Publishing runs in the `release` environment. Protect it once under **Settings → Environments → release**: add the owner as required reviewer and allow deployments from `main` only. Without those rules GitHub creates the environment unprotected, and only the checks in the workflow file remain.

Without **release** ticked, the workflow only builds, and offers the archive as a workflow artifact with a drafted changelog in the run summary.

Publishing an executable is only one gate: verify actual execution, template discovery and installation behavior on the claimed host before distribution.

## Completion and operations

`INSTALLATION.txt` records the exact HTTPS address, project/volume identity, source revision, installer version, log locations and correctly quoted management commands. `alexandria-config.json` keeps the same revision and version as `SourceVersion` and `InstallerVersion`; either reads `unknown` when it could not be determined, such as a source folder without git metadata. `nginx/CLIENT-TRUST.txt` records the public certificate and fingerprints. Trust only the public CA/certificate on clients; keep `.env` and private keys protected. Server readiness does not prove a second device trusts the certificate.

Use `stop` for ordinary downtime and `up -d --no-build --pull never` with the saved explicit project arguments to restart. `down -v` deletes data volumes. Repair/retry retains authoritative settings and already-started services; cancellation stops child work and can leave services running. Back up the complete settings folder **and all named volumes** consistently. The Builder's database backups (below) leave out uploaded files, and the database schema cannot be downgraded.

`Builder --update [--settings <folder>]`, or "Update Alexandria" on the welcome screen, moves an installation to the newest release. When that is newer than this Builder, it downloads the archive, checks it against the manifest's checksum, unpacks it into `versions/<version>/` in the settings folder, tries its `--version` and starts it with `--update --settings <folder>`. The old Builder waits for it, so the terminal and the exit code stay with one program. An update that a newer Builder began is handed to that one too. The manifest comes from `ReleaseFeed`'s address, which `ALEXANDRIA_RELEASES_URL` replaces. The checksum shows a damaged download, not a forged one.

The Builder that does the update copies the release into `versions/<version>/` in the settings folder, backs the database up and builds the images while the old version keeps running. Then it stops everything, copies the Postgres and RabbitMQ volumes and the settings files, starts the new version in steps and opens nginx last. A failure or Ctrl+C before that puts the copies, the old image names and the old containers back. `versions/update.json` records how far it got, so an update that was cut off can be taken back or finished later, also when its containers are gone; until then the setup, the database restore and the Postgres upgrade refuse the installation. An address that cannot be reached after opening is only a warning, so a repair can correct it. The API still runs the migrations at startup; the Builder watches them from outside and waits as long as they run. Change files of the new version are held back from pgBackRest until it opens, so going back leaves no clash in the archive. The backup timer is paused meanwhile and then starts the new Builder. The copies stay until the next update. Garage's volumes are not copied, so a release that changes Garage's version needs its own way back first; a test pins the version for that reason. Builders without a commit (`dotnet run`) have no release to update to.

`Builder --backup database [--project <name>] [--name <text>] [--to <folder>]`, or "Back up the database" on the welcome screen, saves a copy of the database that was restored and compared before it was kept. It finds running Alexandria stacks by their Compose labels, whether or not the Builder installed them. Uploaded files and the settings folder are not included.

`Builder --upgrade database [--project <name>]`, or "Upgrade the database" on the welcome screen, moves a stack's data to the Postgres version its updated Compose file asks for. It goes through such a backup into a new volume, and starts the old database again if anything fails before the switch. Regular backups (below) move to the new version along with it, and if that fails the upgrade completes with a warning and offers to move them on the next run. Installations generated by the Builder are not covered yet, because their Compose file is only rewritten by a repair.

"Set up regular backups" on the welcome screen sets up pgBackRest backups for a stack: a backup folder, optionally an S3 bucket, and a generated passphrase that is shown once and typed back. It is a screen only. It restarts the database once to turn on archiving, refuses a stack that already has backups, and can instead recover a lost machine from its S3 bucket and the saved passphrase. A database created with 16 MB change files is switched to 1 MB files (`pg_resetwal --wal-segsize=1`) during that restart, and new databases are created with them; a stack that had backups before is offered the switch, followed by a full backup, each time "Set up regular backups" opens. From then on every change reaches the backups within an hour (`archive_timeout`), sooner on a busy database. After setup, and later from the same entry for a stack that has backups, it offers a daily schedule: a systemd user timer (`~/.config/systemd/user/alexandria-backup-<project>.timer`) that catches up on missed times and runs `Builder --backup database --type auto --project <name>`, which takes a full backup when the last one is a week old and an incremental one otherwise, then a test restore when the last one that passed is two weeks old. A test restore (also `--type test` or "Back up the database") restores each repository's latest point into a labelled throwaway volume, with the repository and configuration read-only and archiving off, and fails when recovery stops before the repository's newest change file, the copy's migration is older than its newest backup's, or `pg_amcheck` finds damage. It turns on lingering so the timer runs while logged out, and shows a cron line instead on machines without systemd. Backups can also be started from "Back up the database" on the welcome screen, or with `Builder --backup database --type full|incremental|auto|test [--project <name>]` (not combinable with `--name` or `--to`). Retention is 21 days, applied when a new full backup is taken. After every full or incremental backup, test restore and schedule change, the Builder writes `backup-status/<project>.json` beside the stack's Compose file (no secrets or paths in it), which the API mounts read-only for the admin dashboard's Backups card; it creates that folder when it generates an installation, so Docker never makes it as root. The backup container is part of installations generated by the Builder and of the repository's own Compose files; an installation generated before it gets it from a repair.

"Restore the database" on the welcome screen restores the newest state, one backup, a moment in time or a dump folder. It keeps the current database in a volume named `<volume>-before-restore-<UTC time>`, puts it back if anything fails before Alexandria starts, and refuses a backup from a newer Alexandria version than the source knows.

User guides:

- [Installation](../Docs/src/content/docs/getting-started/installation.mdx)
- [Using the Builder](../Docs/src/content/docs/guides/using-the-builder.mdx)
- [First steps and client trust](../Docs/src/content/docs/getting-started/first-steps.mdx)
- [Operations and named failures](../Docs/src/content/docs/guides/operations.mdx)
- [Backup and restore](../Docs/src/content/docs/operations/backup-and-restore.mdx)
- [Separate reference Compose workflow](../Docs/src/content/docs/getting-started/manual-installation.mdx)

Developer hot reload remains the separate `run-dev.sh` / `docker-compose.dev.yml` workflow. Test and acceptance commands are in [the test guide](Builder.Tests/README.md).
