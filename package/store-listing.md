# Microsoft Store: what goes in each box

The Store name is Tidy Here ("Tidy" was taken). Inside, the app is still Tidy. Nothing here is submitted. Ben presses Submit.

## Pricing and availability

All markets, public, as soon as it passes. Price: Free. No trial.

## Properties

- **Category:** Utilities + tools, File managers
- **Does it access, collect, or send personal information?** Yes. Microsoft counts reading documents and screenshots, even when nothing leaves the PC.
- **Privacy policy:** https://tidy.here/privacy
- **Website:** https://tidy.here
- **Support:** hello@hotkeylabs.com. Phone and address stay empty, they would show on the Store page.
- **Declarations:** only "can install to alternate drives". OneDrive backup of Tidy's data is off, to match the privacy page.

## Age ratings

All Other App Types. No to every question. Rated 3+, Everyone. Ben ticks the IARC terms himself.

## Packages

From 1.0.1, three packages from the Windows run, uploaded together: `Tidy-x64.msix` (most PCs), `Tidy-arm64.msix` (Arm PCs, like Snapdragon laptops), and `Tidy-x86.msix` (32-bit PCs). Only Windows 10/11 Desktop ticked. Windows 10 (version 2004) and later, and every Windows 11. 1.0.0 was `Tidy.msix`, 64-bit only.

## Store listing, English (United States)

**Description**

Tidy sorts your Desktop, your Downloads, or any folder you pick. You see where every file is going first, and you can uncheck anything you want to leave alone.

Duplicates, installers for apps you already have, zips you already unzipped, and downloads that never finished go to the Recycle Bin. Undo puts everything back, with the old names.

Switch these on, and Tidy keeps going by itself:

• Name screenshots from the words in them
• Give downloads like "document (3)" a real name
• Sort new downloads into folders

Everything runs on your PC. There's no account, nothing is uploaded, and nothing is ever deleted for good. Tidy is free.

**What's new:** leave empty for the first version.

**Product features**, one per box

- Sort your Desktop, Downloads, or any folder in one click
- See where every file is going before anything moves
- Clear duplicates, old installers, and unfinished downloads
- Name screenshots from the words in them
- Give downloads a real name
- Sort new downloads as they arrive
- Undo anything
- Runs on your PC, with no account

**Short description:** Sorts your Desktop and Downloads into folders in one click. Names screenshots, clears duplicates, and undoes anything.

**Search terms:** tidy, downloads, organize files, desktop, duplicates, screenshots, rename

**Copyright:** © 2026 Ben Gordon

**Pictures**, from `package/pictures`, in this order, with their captions

1. `1-look-first.png` See where everything is going before you tidy.
2. `2-tidied.png` One click, and Downloads are tidy.
3. `3-names-screenshots.png` Screenshots get a name from the words in them.
4. `4-on-its-own.png` Switch these on, and Tidy keeps going by itself.
5. `5-undo-anything.png` Undo puts files back, with their old names.
6. `6-dark.png` Matches your PC in dark mode.

**Store logo, 300 x 300:** `logo-300.png`

## Submission options

**Why it needs runFullTrust:** Tidy is a .NET desktop app that sorts files. It needs full trust to move and rename files in the folders the person picks, to put files in the Recycle Bin and bring them back when they press Undo, to notice new downloads and screenshots when the person switches that on, and to read the list of installed apps so it can spot installers they no longer need. It never goes online.

**Notes for the people testing it** (on the Additional Testing Information page): No account or setup is needed. Open Tidy, press "Look at Downloads", then "Tidy Downloads". Press "Undo" to put everything back. The three automatic switches are off until you turn them on.

## Before submitting

- [x] Real Name, Publisher, and PublisherDisplayName in `AppxManifest.xml`
- [x] Every section filled in and saved in Partner Center, package 1.0.0.0 uploaded
- [x] `privacy.html` live on tidy.here (Dec 20)
