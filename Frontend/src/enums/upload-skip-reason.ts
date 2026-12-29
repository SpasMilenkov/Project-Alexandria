// Mirrors the backend's UploadSkipReason: why a folder upload leaves out a file whose name is
// already taken in its folder.
export enum UploadSkipReason {
  Unchanged = 1,
  Encrypted = 2,
}
