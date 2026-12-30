# Standalone engine status

Synbai Office uses built-in components for document editing, PDF viewing, signing and conversion. No separate office or PDF application is required.

## Available inside Synbai Office

- PDF viewing through the bundled PDFium library.
- PDF digital signing through the Synbai PAdES/CMS implementation and the Windows user certificate store.
- Basic DOCX and XLSX create/edit workflows built into Synbai Office.
- TXT, CSV and RTF editing.
- Native conversion between the formats exposed in the Convert dialog.

## Current limits

- DOCX editing is text-focused. Basic bold, italic, underline and paragraph alignment are retained. Complex layout, images, comments, tracked changes and advanced Word features are not retained when saving an opened document.
- XLSX editing currently exposes the first worksheet. Cell values, formula expressions and bold text formatting are supported. Excel calculates formulas when it opens the saved workbook. Additional sheets and advanced formatting are not preserved.
- PDF-to-DOCX extracts selectable text only. It does not reconstruct scanned content, images or original page layout. DOCX-to-PDF currently exports text.
- OCR for scanned pages is not implemented.
- Language Studio bundles Hunspell dictionaries for supported locales, including Romanian and several major world languages. Chinese and Japanese are translation choices only because the current word-level checker does not segment those writing systems.
- Grammar review is optional and uses a user-selected LanguageTool-compatible endpoint. It defaults to localhost and asks before sending document text to a non-local host. LanguageTool is not bundled; offline grammar review requires a local LanguageTool server.
- The PDF viewer is read-only. PDF signing remains available from the main window.

Converted or edited copies are saved separately, preserving the original file.
