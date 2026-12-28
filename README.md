# Synbai Office

Synbai Office is a lightweight Windows document hub. It opens PDFs with a built-in viewer and hands office documents, signing and other formats off to the installed engines — ONLYOFFICE, Adobe Acrobat or any engine bundled in the `engines\` folder.

## Included in the first release

- smart file selection for PDF, DOC/DOCX, XLS/XLSX, PPT/PPTX, ODF, RTF, TXT and CSV;
- built-in PDF viewer (Pdfium-based): page navigation, zoom, dark theme, password retry — no external PDF app required;
- built-in TXT/CSV/RTF editor (dark theme): encoding and end-of-line detection, CSV table view with automatic delimiter detection, find & replace — edit plain-text files with no office engine installed;
- engine registry with a "Motoare" window: bundled engines in `engines\`, installed apps, or user overrides in `settings.json`;
- open office documents in ONLYOFFICE;
- open PDFs with an external PDF engine (Acrobat or a bundled engine) — from the viewer's "Open in external engine" button and for the signing handoff;
- export/convert handoff to ONLYOFFICE;
- Windows certificate-store discovery for valid user certificates with private keys;
- digital-signature workflow handoff to Acrobat;
- optional PayPal Donate button with a minimum of 5 EUR.
- Synbai Office AI via a local Ollama model; Qwen 3.5 4B is the default when available.
- Language Studio with Romanian and English as primary languages, 49 local Hunspell packs, and opt-in online translation.

The dictionary source is the official LibreOffice dictionaries repository. A future language-pack manager can download additional packs on demand while preserving each pack's license and attribution. Grammar checking can connect to a self-hosted LanguageTool server or its documented HTTP API; remote text checking is never automatic.

Synbai Office does not copy or redistribute Adobe or ONLYOFFICE code. It integrates with the applications already installed on the user's computer.

## Building

- Requires the **.NET 10 SDK** (`dotnet --list-sdks` must include 10.x); the project targets `net10.0-windows`.
- Portable release: `.\build-release.ps1` — runs `dotnet publish` (single-file, win-x64, self-contained) and produces `dist\SynbaiOffice-<version>-win-x64.zip` with dictionaries, logo and stickers included, plus a `.sha256` checksum. Add `-WithInstaller` to also build the Inno Setup installer (needs Inno Setup 6).
- Installer: `iscc SynbaiOffice.iss` produces `dist\SynbaiOfficeSetup-<version>.exe`.

## Troubleshooting

Unexpected errors are logged to `logs\synbai-<date>.log` next to the executable and shown in a friendly dialog.
