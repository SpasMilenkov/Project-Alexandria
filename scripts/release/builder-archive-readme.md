# Alexandria Builder

The installer for Alexandria on a Linux x86-64 machine with Docker. It needs glibc 2.39 or newer,
as on Ubuntu 24.04, and no .NET runtime. Keep `Builder`, `Templates` and `Source` together.

## Update an existing installation

```bash
./Builder --update
```

It moves the installation to the version in `VERSION`, built from the `Source` folder here, or
offers to download a newer one when there is one. The database is backed up first, and if anything
fails before the new version is open, the previous one comes back by itself. Nothing changes until
you confirm it.

## Install Alexandria

A new installation is built from a source checkout of that same version, which has to stay where
it is afterwards:

```bash
git clone --branch v<version> https://github.com/SpasMilenkov/Project-Alexandria.git alexandria
./Builder
```

Point the wizard to that checkout when it asks for the source folder. `./Builder --help` lists
the backup, restore and upgrade commands, and `./Builder --version` prints the version and commit.
