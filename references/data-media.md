# Data, Documents & Media Processing

- **CSV/TSV/JSON/YAML/XML**: inspect shape first (head, row count, columns, types), then transform with `jq`, `yq`, `csvkit`, `awk`, or Python/pandas. Never overwrite the source; write to a new file and validate output.
- **Excel/Word/PowerPoint**: use `openpyxl`, `pandas`, `python-docx`, `python-pptx`, or LibreOffice headless (`soffice --headless --convert-to pdf file.docx`). Preserve formulas/formatting; keep the original.
- **PDF**: text `pdftotext`, `pdfplumber`; merge/split `qpdf`/`pypdf`; OCR `ocrmypdf`/`tesseract` (Turkish: `-l tur`); images `pdftoppm`.
- **Images**: `ImageMagick` (`magick`), `ffmpeg`, Pillow. Batch-convert into a new folder, check a sample.
- **Audio/Video**: `ffmpeg` (convert, trim, extract audio, compress). Use `-n`/new output names to avoid overwrite; check duration/codec with `ffprobe`.
- **Databases**: SQLite (`sqlite3`), Postgres (`psql`), MySQL (`mysql`). Run `SELECT` first; wrap modifications in a transaction; back up before `UPDATE/DELETE/DROP` (🔴 for production or unbounded writes). Never print connection strings with passwords.
- **Text encoding & Turkish characters**: always read/write UTF-8 explicitly. Watch for `İ/ı` casing issues (`tr_TR` locale) and Windows-1254 legacy files.
- **Large data**: stream, sample, or chunk; don't load multi-GB files into memory.
