# Changelog

Release notes for Alexandria, newest first. Each release's notes are its section here. Draft one
with `scripts/release/notes.sh add <version>`, edit it, and commit it before releasing.

## 0.1.0

The first tagged release of Alexandria, and the first Builder you can download instead of
compiling it yourself.

- The Builder comes as a native executable for Linux x86-64 with glibc 2.39 or newer, such as
  Ubuntu 24.04. It needs Docker, but no .NET runtime.
- A downloaded Builder installs from a source checkout of the same version
  (`git clone --branch v0.1.0`) and refuses any other version, so its templates always match
  the code it builds.
- The images are still built from that checkout on your machine.
