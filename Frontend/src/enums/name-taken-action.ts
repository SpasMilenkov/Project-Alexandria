// Mirrors the backend's NameTakenAction: what an upload does when its folder already has a file
// with the same name.
export enum NameTakenAction {
  NewVersion = 0,
  KeepBoth = 1,
}
