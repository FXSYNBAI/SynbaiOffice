# Synbai Office

Synbai Office is a standalone Windows workspace for common document tasks. Its document, spreadsheet, PDF viewing, PDF signing, and conversion workflows are provided by built-in Synbai components. They do not require a separate Office or PDF application.

## Features

- **Light desktop interface:** an Office-style ribbon, rounded controls, and a light theme.
- **Synbai Writer:** create and edit DOCX text with basic bold, italic, underline, and paragraph alignment. Complex DOCX layouts, images, and advanced features are not fully preserved when editing.
- **Synbai Sheets:** create XLSX workbooks and edit the first worksheet. Cell values, formula expressions, and bold formatting are supported. Formula results are stored as expressions for compatible spreadsheet software to calculate; additional worksheets and advanced formatting are not preserved.
- **PDF viewer:** view PDFs with the bundled PDFium library, navigate pages, and zoom. Encrypted PDFs can request a password.
- **PDF signing:** sign PDFs inside Synbai Office with an RSA certificate and private key from the current Windows user certificate store. Signing uses PAdES/CMS with SHA-256. Password-protected PDFs are not supported for app signing.
- **Conversion:** convert between DOCX, PDF, XLSX, CSV, TXT, RTF, and HTML where the source/target pair is offered. Conversion writes a separate file and leaves the original unchanged. PDF-to-DOCX extracts selectable text; it does not reconstruct scanned pages, page layout, or embedded images. DOCX-to-PDF currently exports text and does not preserve complex layout or images.
- **Writing and language:** Hunspell spelling dictionaries are bundled for many locales, including Romanian and several major world languages. Writer includes local autocorrect while typing. Chinese and Japanese dictionaries are available for translation only. Optional grammar review connects to a LanguageTool-compatible server; the grammar server is not bundled, and text is sent only when the user starts a check.

OCR for scanned pages is not included. Editing or converting a signed PDF creates a different document and does not carry its original signature over.

## Build and package

- Requires the .NET 10 SDK and targets `net10.0-windows`.
- Build: `dotnet build SynbaiOffice.csproj -c Release`.
- PDF signing regression checks: `dotnet run --project tests\SigningSelfTest\SigningSelfTest.csproj -c Release`.
- Portable release: `powershell -ExecutionPolicy Bypass -File .\build-release.ps1` produces a self-contained win-x64 ZIP and SHA-256 file. Add `-WithInstaller` to build the Inno Setup installer (requires Inno Setup 6).
- Azure Artifact Signing: sign the published executable with `sign-release.ps1 -Version 0.2.1 -Target Executable`; build the installer and sign it with `-Target Installer`.
- Microsoft Store package: `BUILD_MSIX.ps1 -Version 0.2.1.0` packages the staged release. Partner Center signs the package during Store publishing; the included executable is Authenticode-signed before packaging.
