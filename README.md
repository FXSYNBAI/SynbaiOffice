# Synbai Office

Synbai Office is a standalone Windows document workspace. Its current built-in tools include a Word-style DOCX editor, a spreadsheet editor, a PDF viewer, a local PAdES signer, and a format converter. These workflows run through built-in Synbai components.

## Built-in tools

- **Synbai Writer:** create and edit DOCX text with basic bold, italic, underline and paragraph alignment. Opening a complex DOCX and saving an edited copy does not preserve all original layout, images or advanced Word features.
- **Synbai Sheets:** create XLSX workbooks and edit the first worksheet of an XLSX file. Cell values, formula expressions and bold formatting are supported. Formula results are calculated by Excel when it opens the file; additional worksheets and advanced formatting are not preserved.
- **Synbai PDF Viewer:** view PDFs with the bundled PDFium library, navigate pages and zoom. Encrypted PDFs can request a password.
- **Synbai PDF Signing:** sign PDFs inside Synbai Office with a valid RSA certificate and private key from the current Windows user certificate store. Signing uses PAdES/CMS with SHA-256. Password-protected PDFs are not supported for app signing.
- **Synbai Convert:** convert between DOCX, PDF, XLSX, CSV, TXT, RTF and HTML where the source/target pair is offered. Conversion writes a separate file and leaves the original unchanged. PDF-to-DOCX extracts selectable text; it does not reconstruct scanned pages, page layout or embedded images. DOCX-to-PDF currently exports text and does not preserve complex layout or images.
- **OCR:** scanned-page recognition is not included yet.
- **Spellcheck:** Language Studio uses Hunspell dictionaries bundled for many locales, including Romanian and several major world languages. Chinese and Japanese are listed for translation only. Grammar review is optional and connects to a LanguageTool-compatible server; the default is a local server and no text is sent until the user starts a check. LanguageTool itself is not bundled.

Editing or converting a signed PDF creates a different document and does not carry its original signature over.

## Building

- Requires the .NET 10 SDK and targets `net10.0-windows`.
- Restore/build: `dotnet build SynbaiOffice.csproj -c Release`.
- PDF signing regression checks: `dotnet run --project tests\SigningSelfTest\SigningSelfTest.csproj -c Release`.
- Portable release: `.\build-release.ps1` produces a self-contained win-x64 ZIP and SHA-256 file. Add `-WithInstaller` to build the Inno Setup installer (requires Inno Setup 6).
- Azure Artifact Signing: sign the published executable with `sign-release.ps1 -Version 0.2.1 -Target Executable`; build the installer and sign it with `-Target Installer`.
- Microsoft Store: `BUILD_MSIX.ps1 -Version 0.2.1.0` packages the staged release. Partner Center signs the package during Store publishing; the included executable is Authenticode-signed before packaging.
