# Arcade League Bridge v0.6.0 – Avalonia Preview 4

## Submission popup visual correction

- Replaced the approximate submission-window layout with the approved submission-popup design reference already included in `Docs/approved-submission-popup-design-reference.png`.
- Added a popup background asset derived from that reference. The CRT display aperture is transparent so the actual captured screenshot is rendered inside the original monitor bezel; the overlapping red Submit Score button remains in front as designed.
- Live machine connection state, machine name and canonical Arcade League username replace the sample values in the reference artwork.
- The live Challenge selector and score/time input replace the reference placeholders while retaining the existing submission and validation workflow.
- The large red Submit Score button, Settings button, Controls button and close control are interactive hotspots layered over the approved artwork.
- Settings and Controls actions close the modal submission window and navigate to the corresponding pages in the main setup window.
- F5 continues to refresh live Challenges; R continues to retake the screenshot; existing cabinet navigation/confirm/back shortcuts are unchanged.
- The main launch window remains the setup dashboard for connection checks, pairing, Settings and Keys & Controls. The submission popup is a separate window.

## Backend and safety scope

- No API contracts, authentication, screenshot evidence files, upload logic, submission validation, retry/idempotency logic or production services were changed.
- The screenshot shown in the popup is only a display preview; the original captured file remains the evidence uploaded by the existing workflow.
- No website deployment, Supabase migration or production-data change was performed.

## Build status

- Source-level AXAML/XML validation is performed for this package.
- A .NET build could not be run in the authoring environment because the .NET SDK is unavailable. Please run `dotnet clean`, `dotnet restore` and `dotnet build -c Release` locally.
