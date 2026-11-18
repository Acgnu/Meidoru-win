# ADB Device Sync

## Bundled runtime

The application uses `Assets/adb/adb.exe` relative to the installed application.
It does not use PATH or the developer's SDK installation at runtime.

The files were copied from `D:\Google\Android\SDK\platform-tools`:

- `adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`, `libwinpthread-1.dll`
- `NOTICE.txt` and `source.properties`
- Supplied package revision: **28.0.0**

The project copies these files to both build and publish output, including when
the managed application is published as a single file. Distribute the complete
output folder, including `Assets/adb` and its notices.

## Connection and compatibility

- Enable USB debugging and authorize the computer on the Android device.
- Discovery starts when the sync page is opened, not during construction.
- The device selector includes unauthorized/offline states. Only an authorized
  `device` state can perform file operations.
- Internal shared storage and accessible `/storage/<volume-id>` storage are
  discovered. App-private data, root-only paths and inaccessible volumes are not
  supported. Shell permissions, removable storage and media indexing vary by
  device; they have not been verified on a physical device in this migration.
- Remote commands require Android shell utilities `readlink -f`, `mkdir`,
  `mv -n` and `rm`, and ADB shell exit-status support.
- The supplied ADB is an older version. No new compression flags or wireless
  pairing commands are used. Updating it means replacing its companion DLLs and
  notices together, not just `adb.exe`.

## Preserved sync rules

- Existing `media_sync_config` database rows and enabled flags are reused.
- Mobile paths remain relative to the selected storage, for example
  `DCIM/Camera`. Legacy backslashes/leading separators are accepted.
- Only files immediately inside each configured directory are compared.
- Comparison remains filename-based, not hash/mtime-based. Equal filenames are
  not overwritten. Missing files can be copied in either direction.
- The original auto-rename rule is preserved before comparison: rename only
  when Windows filename extraction differs from the device-reported bare name,
  using `yyyyMMddHHmmss_auto_rename_` plus six random characters and the original
  extension, with a notification. Names containing a Windows directory separator
  are still skipped with a notification. This is not expanded to every
  Windows-incompatible name. ADB reports actual directory entry names, so the
  legacy slash-containing-name case does not occur in normal ADB listings.
- Leaving the sync page keeps its current task, queue, selection and progress.
  Returning reuses the cached page and does not restart scanning.
- Right click excludes an item from the current sync list; it does not delete it.
- Double click opens a PC file, or downloads a phone file into an isolated
  application cache and opens it.
- Delete on the PC still uses the recycle bin. Delete on Android permanently
  deletes only the selected file.
- Photos, album art and video thumbnails load asynchronously in file-list order.
  Video thumbnails use installed Windows thumbnail handlers; unsupported codecs
  retain the file-type icon. A first remote preview may require downloading the
  full file, but directory scanning never downloads media for thumbnails.

## Safety and intentional changes

- Case-only conflicts are displayed but blocked from copying; resolve the name
  on the source device and refresh.
- Each queued operation captures the device serial, storage and directory.
  Device file operations are serialized, and active sync/delete cancels
  lower-priority preview transfers.
- Shell parameters are single-quoted independently of Windows process argument
  quoting. Paths with `..`, root directories and symlinks escaping the selected
  storage are rejected. File symlinks are excluded from scans.
- Upload/download writes a unique `.meidoru-<id>.part`, then commits to the
  destination and allows replacing an existing file. Source
  files are not rejected if their size or modification time changes during a
  transfer. This is not a cryptographic integrity check.
- Each device-file refresh clears the application's phone-preview cache
  subdirectory before new previews are downloaded.
- Delete addresses the selected file directly, does not use recursive deletion
  or wildcards, and removes the row after the delete command completes. No
  operation calls `adb kill-server`.
- Stop takes effect between files, so the current transfer is allowed to finish.
  It does not cancel the shared ADB server or the current ADB client operation.
  A device command that has already committed cannot be rolled back; refresh to
  confirm state after an interrupted delete/rename.
- Explicitly stopping a task takes effect between files and leaves the current
  list available for further actions; page navigation does not cancel tasks.
- A disconnected upload can leave its uniquely named `.part` file on the phone;
  scans ignore these files. No broad automatic remote cleanup is performed.
- Media scanner notification is best effort after a committed upload/delete/rename.
  Notification failure does not turn a successful file operation into a retry.

## Validation boundary

This migration intentionally does not run ADB, enumerate connected devices,
launch the application, or perform a physical-device transfer/delete test.
Build/publish checks and the offline regression program use only local files
and a fake `IAdbProcessRunner`. Real device authorization, storage behavior,
throughput, cancellation and media-library refresh remain to be verified later.

Offline checks:

```powershell
dotnet run --project tests/AdbSyncOffline/AdbSyncOffline.csproj
dotnet run --project tests/AdbWorkflowOffline/AdbWorkflowOffline.csproj
```
