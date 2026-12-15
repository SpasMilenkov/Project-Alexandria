# Alexandria Builder

The installer for Alexandria on a Linux x86-64 machine with Docker. It needs glibc 2.39 or newer,
as on Ubuntu 24.04, and no .NET runtime. Keep `Builder` and the `Templates` folder together.

This Builder installs the version in `VERSION`, and it builds Alexandria from a source checkout
of that same version:

```bash
git clone --branch v<version> https://github.com/SpasMilenkov/Project-Alexandria.git alexandria
./Builder
```

Point the wizard to that checkout when it asks for the source folder. `./Builder --help` lists
the backup, restore and upgrade commands, and `./Builder --version` prints the version and commit.
