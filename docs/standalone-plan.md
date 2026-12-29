# Plan standalone: Synbai fără dependență de ONLYOFFICE / Acrobat

Data: 2026-12-28
Stare: pașii 1–4 sunt gata (EngineRegistry + „Motoare", preview PDF
standalone, editor TXT/CSV/RTF, semnare PAdES în aplicație); pașii 5–6
(OCR, motor office complet) rămân opționale

## Context

Synbai Office funcționează în prezent ca „hub" care lansează documente în
ONLYOFFICE și Adobe Acrobat/Reader. Dacă aplicațiile nu sunt instalate,
utilizatorul primește doar un avertisment. Planul de față descrie cum poate
Synbai Office să devină complet standalone — să deschidă, editeze și semneze
documente cu motoare proprii — fără ca utilizatorul să instaleze altceva.

## Principiu: arhitectură pe motoare înlocuibile

Zilnic, fișierele sunt deschise de „motorul" corespunzător tipului. Un
`EngineRegistry` decide, pentru fiecare tip de fișier, care motor folosește,
în următoarea ordine de priorități:

1. **Motor inclus în pachet** (`engines\` lângă executabil) — standardul
   implicit, garantează funcționarea fără instalări externe;
2. **Aplicația instalată de utilizator** (registry App Paths / Program Files)
   — folosită dacă utilizatorul preferă ONLYOFFICE/Acrobat (comportamentul
   de azi, prin `AppResolver`);
3. **Executable ales manual de utilizator** — în fereastra de setări,
   „Selectează altă aplicație", memorat în setări (fișier de configurație
   JSON lângă exe sau în `%AppData%\SynbaiOffice`).

Prioritatea 1 nu e absolută: dacă există un override explicit al utilizatorului
(punctul 3), are întotdeauna prioritate.

## Ce ar trebui inclus ca motoare

### Editare documente de birou (DOCX, XLSX, PPTX, ODF, RTF, TXT, CSV)
- **Variantă minimă (recomandată la început):** integrare
  `OpenXML SDK`/document flow pentru TXT/CSV/RTF (editare simplă în fereastră
  proprie) — cost mic, acoperă o parte din usage.
- **Variantă completă:** embeduirea unui motor de tip LibreOffice headless
  sau a unui motor web-based (ex. Canvas-lite/OnlyOffice engine) în fereastra
  aplicației — mare, dar dă editare reală.
- Efort estimat: 2–3 luni pentru varianta minimă; 6+ luni pentru varianta completă.

### PDF (redare + completare)
- **Citire/afișare:** `PdfiumViewer`/`WebView2` cu `pdf.js` — licență BSD,
  fără cost, fără dependențe externe.
- **Completare formular:** `PdfSharp` (MIT) sau `iText7` (AGPL — necesită
  analiză juridică; alternativ `PDFsharp`/`Docnet`).
- **Semnare digitală:** `Security.Cryptography` + PDF signature standard
  (PAdES de bază) — pentru încredere deplină e nevoie de certificatul
  utilizatorului din store-ul Windows (deja descoperit de Synbai).

### OCR (opțional, pentru PDF-uri scanate)
- `Tesseract` (Apache 2.0) — embed ușor, modele .traineddata în `engines\`.

### Corectare ortografică — DEJA standalone
Dicționarele Hunspell sunt deja împachetate (49 de limbi, `assets\`), deci
această funcție nu depinde de nimic extern. Corectarea gramaticală prin
LanguageTool rămâne opțional/local.

## Structura de fișiere propusă

```
SynbaiOffice.exe
engines\
  office\        (motorul de editare, dacă e ales varianta completă)
  pdf\           (Pdfium/Docnet + resurse)
  ocr\           (Tesseract + date antrenate)
settings.json    (alegerile utilizatorului: motor preferat, exe-uri custom)
assets\dictionaries\...
```

## Pași de implementare (ordine sugerată)

1. ✅ `EngineRegistry` + fereastra de setări „Motoare" (alegere motor/executabil
   per tip de fișier, cu persistare); `MainForm.Launch` devine
   `EngineRegistry.Open(file, kind)` în loc de apeluri directe.
   - Implementat: `src/EngineRegistry.cs` (prioritate: override utilizator →
     motor bundled `engines\` → aplicație instalată via `AppResolver`),
     `src/EnginesForm.cs` (combo per tip, reset, cale settings.json),
     structura `engines\{office,pdf,ocr}\` + suport în `.iss`/`build-release.ps1`.
2. ✅ PDF preview standalone (Pdfium) — vizualizator integrat `src/PdfViewerForm.cs`
   bazat pe `PdfiumViewer` 2.13.0 (licență BSD-family), nativ `pdfium.dll`
   împachetat în binar. Include: navigare pe pagini, zoom (moduri Potrivit
   paginii / La lățime / La înălțime + +/−), temă dark, retry la parolă (3
   încercări, dialog dedicat), mesaj prietenos în română pentru erori Pdfium,
   fallback „Deschide în motor extern" (`EngineRegistry.KindPdf`).
   `MainForm`: butonul „Deschide PDF" folosește vizualizatorul integrat pentru
   fișiere `.pdf`; motorul extern rămâne fallback. Semnarea (`SignWithAcrobat`)
   rămâne externă (pas 4).
3. ✅ TXT/CSV/RTF editor standalone — editor integrat `src/TextEditorForm.cs`
   (varianta minimă din plan): TXT/CSV prin `TextBox` cu detectare de encoding
   (BOM → UTF-8 strict → Windows-1250) și preservarea sfârșitului de linie;
   RTF prin `RichTextBox` nativ. CSV afișabil și ca tabel (comutarea „Tabel"/
   „Text") cu detectare automată a delimitatorului (`,` `;` tab), parser cu
   quote-uri/escape, „Caută/Înlocuiește", salvare cu encoding/EOL original,
   comutare la „Deschide în motor" (`EngineRegistry.KindOffice`). Fără motor
   extern instalat; motorul extern rămâne opțional. `MainForm`: butonul
   „Deschide în editor" pentru `.txt`/`.csv`/`.rtf`.
4. ✅ Semnare PDF cu certificat din store (PAdES de bază) — implementată complet:
   `src/PdfSigner.cs` (actualizare incrementală, câmp de semnătură + widget vizibil pe ultima
   pagină, bucla de convergență /ByteRange), `src/PdfCms.cs` (CMS/PKCS#7 detacat în DER,
   RSA-SHA256 + SHA-256, fără hook-uri interne), `src/PdfParser.cs` (suport parser).
   `MainForm`: butonul „Semnează în aplicație" + dublu-clic pe certificat; certificate din
   store-ul Windows (My/CurrentUser, cu cheie privată locală), dialog suprascriere/copie
   `_semnat.pdf`, erori prietenoase. „Semnează cu Acrobat" rămâne fallback.
   Semnătura este PAdES-B-B (fără TSA); pentru PAdES-B-T se va adăuga un timestamp RFC 3161.
   Detalii: `docs/audit-2026-12-29.md`.
5. (Opțional) OCR Tesseract.
6. (Opțional, mare) motor de editare office complet.

## Beneficii estimate

- Utilizatorul fără ONLYOFFICE/Acrobat poate citi PDF-uri și edita TXT/CSV
  imediat după instalare (zero instalări suplimentare).
- Dimensiunea pachetului crește moderat pentru PDF/OCR (≈ 30–60 MB).
- Menține compatibilitatea cu utilizatorii care vor explicit
  ONLYOFFICE/Acrobat (override + App Paths existente).

## Riscuri

- Licențe: verificat per motor înainte de includere (pdf.js BSD,
  Tesseract Apache 2.0, PdfSharp MIT; iText AGPL → evitat).
- Semnarea digitală „de sine" e tehnic simplă, dar încrederea pieței cere
  testare interop (Acrobat validation etc.) — de aceea e pas 4, nu pas 1.
- Un motor office complet e cel mai scump pas; se poate amâna sau renunța
  dacă adoptarea o cere altfel.