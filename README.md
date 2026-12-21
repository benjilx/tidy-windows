# Tidy for Windows

Sorts your Desktop and Downloads into folders in one click. Version 0.1.0, not released.

## What it does

- Tidies Desktop, Downloads, or any folder you pick. You see where every file is going first, and can uncheck any of them.
- Puts duplicates, installers for apps you already have, zips you already unzipped, and downloads that never finished in the Recycle Bin.
- Undo puts everything back, with the old names.
- On its own, if you switch it on: names screenshots from the words in them, gives "document (3)" a real name, and sorts new downloads.
- Everything runs on the PC. Nothing is uploaded, and nothing is ever deleted for good.

## Not here yet

The Microsoft Store page (the package is ready, the account isn't), right-click in File Explorer, Vacuum Seal, One PDF, Storage, Keep or Trash, Swish. Tidy Notes and Finder tags are Mac only.

## Where things are

| Folder | What it is |
| --- | --- |
| `src/Tidy.Core` | The rules: sorting, names, duplicates, moving, undo. Runs anywhere. |
| `src/Tidy` | The app. `Platform` is the part that talks to Windows, `UI` is the screens. |
| `tests/Tidy.Core.Tests` | The rules' tests. Run anywhere. |
| `tests/Tidy.Windows.Tests` | The real Recycle Bin, text reader, and registry. Run on Windows only. |
| `package` | The Microsoft Store package, its icons, and a draft of the listing. |
| `.github` | Runs on GitHub's Windows PC on every push: the tests, `try.ps1` (uses the app like a person), and the Store package. Keeps the app and pictures. |

## Commands

On this Mac, first:

```bash
export DOTNET_ROOT=$HOME/.local/dotnet PATH=$HOME/.local/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
```

Test the rules:

```bash
dotnet test tests/Tidy.Core.Tests
```

Draw every screen, light and dark, and click through them:

```bash
dotnet run --project src/Tidy -f net10.0 -- pictures
```

Make the Windows app, one file:

```bash
dotnet publish src/Tidy -c Release -f net10.0-windows10.0.19041.0 -r win-x64 -o out
```
