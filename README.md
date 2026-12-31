# UPS MaxiCode Studio – decoder, encoder & label printer

A local, offline tool for MaxiCode (ISO/IEC 16023), the hexagon code with the bullseye
that UPS prints on its shipping labels.

* **DECODE** – reads label PDFs, photos, scans and screenshots and shows **every step**, the way a
  sorter's reader works through a symbol: finder → grid → modules → codewords → Reed-Solomon →
  characters → UPS fields.
* **ENCODE** – builds the MaxiCode from shipment data exactly like UPS does. Re-encoding real UPS
  labels reproduces **all 144 codewords identically** (verified on current ups.com labels and on
  older US labels).
* **LABEL** – prints the complete UPS 4 × 6 in label with the same fonts, positions and symbols as
  the labels from the UPS label API, and reads every code on it back.

## Start

Double-click **`start.bat`**. It opens <http://127.0.0.1:5077> in your browser. The
console window is the decoder service; close it to stop.

* First start builds the program into `app\` (needs the .NET 8 SDK, which is already on this PC).
* Then drop a label **PDF** or an image on the page, click to choose a file, or press **Ctrl+V** to
  paste a screenshot.
* Supported: PDF (rendered with the PDF engine built into Windows), PNG, JPG, BMP, GIF, TIFF, WebP.
  Photos, scans and screenshots work; the symbol can be rotated, mirrored, skewed or on curved paper.
* Nothing leaves the PC – the server only listens on 127.0.0.1.

## Encoder (ENCODE tab)

Fill in the same data a UPS shipping system writes into the MaxiCode; the symbol is generated as you type.

| Field | What UPS stores |
|---|---|
| Postal code | Primary message. Numeric (US ZIP) → mode 2, otherwise mode 3 (max. 6 characters). Spaces/hyphens are removed (`1012 AB` → `1012AB`); a US 5-digit ZIP becomes ZIP+4 with `0000`. |
| Country | ISO 3166 numeric (840 USA, 276 Germany, 528 Netherlands …). |
| Class of service | 3 digits. Left empty, it is derived from the tracking number (service indicator `91` → `091`). |
| Tracking number | Enter the full `1Z…` number. The tool checks the check digit, takes the shipper account from it and stores `1Z` + package number + check digit (10 characters), as UPS does. |
| Shipper, SCAC, pickup day (date → Julian day), shipment ID, package n/x, weight (rounded up to whole units), address-validated flag, street (UPS leaves it empty), city, state | Secondary message, separated by `GS`. |

**UPS encoder style**: *Current* matches labels from ups.com (2026). *Legacy* matches older UPS
systems, which write one extra `LATCH B` codeword after `EOT`. *Auto* picks the style that matches
a compared symbol.

Every generated symbol is **rendered and read back by the decoder** – the status shows `VERIFIED`
only if the data and all 144 codewords come back identical.

* **Download PNG** (203 / 300 / 600 dpi, dpi stored in the file) or **SVG** (exact millimetres,
  ISO size 28.1 × 26.9 mm at module X = 0.938 mm, adjustable).
* **Use in encoder ▸** on the decoder page copies a decoded label into the encoder and compares all
  144 codewords with the original UPS symbol (`IDENTICAL TO THE SCANNED UPS SYMBOL`).
* **Raw data**: encode any data string (`<RS>`, `<GS>`, `<EOT>` escapes) instead of the fields.

## Label printer (LABEL tab)

Prints the whole UPS shipping label the way the UPS label API lays it out (UPS API labels are
1200 × 800 px images at 200 dpi, 6 × 4 in). The label is redrawn as you type.

* **Same fonts** – Open Sans SemiBold, Bold and Condensed Bold (the fonts in the UPS label images),
  each text style stretched horizontally by the same factor UPS uses.
* **Same positions** – every rule, text line, barcode and the MaxiCode were measured pixel by pixel
  on real UPS labels. MaxiCode, postal barcode and tracking barcode come out **pixel-identical** to
  UPS's; text matches within a few pixels (UPS's rasteriser spaces some glyphs slightly differently).
* **Same symbols** – the MaxiCode from the encoder, printed with UPS's 6 × 7 px hexagon dots and
  UPS's bullseye; Code 128 barcodes with 3 px modules and UPS's code-set choices
  (e.g. `[Start B]1Z999AA1[C]6800123453`).
* **Two layouts** – *Standard* (ups.com / API shipping label with large tracking barcode and big service
  name) and *Return* (compact tracking section, as on UPS return labels).
* **Bottom section, freely combinable on both layouts** – BILLING and DESC, an optional text line under
  DESC (e.g. `RETURN SERVICE - PAYMENT GUARANTEED`), an optional reference line (`Ret Auth No.: …`,
  caption editable) with a centred reference barcode, the big mark at the right (`EDI`, `RS`, any text or
  none) and the present-box icon (on/off). A reference barcode needs the room of the compact tracking
  section, so a Standard label with one is printed with the compact tracking section, as UPS does.
* **Barcodes stay centred** – tracking, postal and reference barcodes are centred on the same points as
  on the UPS labels (whole pixels, 10-module quiet zone), so they do not move when the data and with it
  the barcode width changes.
* **Printed fields** – ship-from block (as typed, max. 6 lines), weight, `n OF x`, SHP#, SHP WT,
  DATE, DWT, SHIP TO (name, phone, company, street, postal code + city + state, country), MaxiCode,
  routing code (ISO alpha-3 country + URC, e.g. `NLD 104 0-01`), postal barcode (`421` + country +
  postal code), service name and icon, tracking number and barcode, BILLING, DESC, footer lines.
  The MaxiCode's class of service comes from the tracking number unless you pick one in *Class of service*.
  The state is printed in full; only its first 2 characters go into the MaxiCode, as UPS does.
* **Verified** – after printing, the MaxiCode (all 144 codewords) and every barcode are read back
  from the label image; `LABEL VERIFIED` appears only when all of them return exactly the printed data.
* **Downloads** (buttons right under the label status) – **Download label PDF** (4 × 6 in page, ready for a
  label printer), PDF A4 (label turned like on the ups.com print page), PNG (portrait, 200 / 400 / 600 dpi)
  and *UPS API image* (1400 × 800 landscape, the layout UPS returns). On narrow windows the label and
  these buttons are shown above the form.
* **PDF print size** – 100 % prints the label at its real UPS size (4 × 6 in, 0.38 mm barcode modules,
  as ups.com prints it). 91 % gives the size of a label printed from the Apple return page in a browser,
  which scales the UPS image down.
* **Copy from encoder** fills in the MaxiCode fields from the ENCODE tab, **MaxiCode in encoder ▸**
  shows the label's MaxiCode with all details, **Read it in decoder ▸** scans the printed label.

Tracking number, shipment number (SHP#), routing code (URC) and billing text are issued by UPS for
each shipment (UPS Shipping API response or ups.com). Labels carry *SAMPLE – NOT VALID FOR SHIPPING*
unless you switch it off; print them without it only for shipments that UPS created.

## What you see

| Area | Content |
|---|---|
| **Sorter display** | READ OK / NO READ, mode, Reed-Solomon errors per block, then big tiles: postal code, country, class of service, tracking number (rebuilt full `1Z…` number + check-digit test), carrier, shipper account, package n/x, weight, pickup day (Julian → date), address-validation flag, ship-to address. Hover a tile to highlight its characters, codewords and modules. |
| **Image overlay** | Finder rings and the measured edge points, symbol outline, every sampled module (red = dark, green ring = light), the 20 fixed orientation modules (purple) and every module that Reed-Solomon had to correct (yellow ring). |
| **Data stream** | Every decoded character as a chip, coloured by field, with control characters shown as `<RS>`, `<GS>`, `<EOT>`. Plus the visible string, the hex bytes and a field table. |
| **Character trace** | The decoder walking through the codewords: codeword #, value, 6-bit binary, active code set (A–E), output and meaning – shifts, latches, numeric shift, ECI, padding, and the primary-message fields inserted after `[)>RS01GS96`. |
| **Codewords & Reed-Solomon** | All 144 codewords (primary / secondary-even / secondary-odd, data / ECC), raw → corrected values, and per-block error counts vs. capacity. |
| **Symbol map** | The 33 × 30 hexagon matrix redrawn upright, as read. Hover a hexagon to see its grey value, bit and codeword. |
| **Primary message bits** | Mode 2/3: exactly which bits of codewords 0–9 encode postal code, country and service. |
| **Machine log** | Timing and decisions of each stage. |

You can also paste a raw scanner string (e.g. from a hand scanner in keyboard mode) into the text box;
`<RS>`, `<GS>`, `<EOT>`, `\x1d` and `^029` escapes are understood.

## UPS MaxiCode data layout (mode 2 / 3)

```
[)> RS 01 GS 96 <postal code> GS <country> GS <class of service> GS <tracking no.> GS UPSN GS
<shipper no.> GS <julian pickup day> GS <shipment id> GS <n/x> GS <weight> GS <Y|N> GS
<street> GS <city> GS <state> RS EOT
```

Postal code, country and class of service are stored as binary numbers in the strongly protected
**primary message** (codewords 0–19). The rest is text in the **secondary message**, split into two
interleaved Reed-Solomon blocks.

## Command line

```
app\MaxiCodeDecoder.exe label.png              colour report in the console
app\MaxiCodeDecoder.exe label.png --full       … including the 144 codewords
app\MaxiCodeDecoder.exe label.png --json       full machine-readable result
app\MaxiCodeDecoder.exe label.png --overlay    writes label.overlay.png with the sampled grid
app\MaxiCodeDecoder.exe --port 8080 --no-browser
app\MaxiCodeDecoder.exe --selftest [folder]    built-in tests (+ optional reference images with .txt)
app\MaxiCodeDecoder.exe --label-compare label.json ups.png diff.png
                                               pixel comparison of a generated label with a UPS label
                                               image (portrait 800 × 1200 px, 200 dpi); label.json uses
                                               the LABEL tab field names
```

## How the reader works

1. **Finder** – three binarisations; each row and column is scanned for the 11-run pattern
   D L D L D (L) D L D L D. Candidates are verified in 8 directions and re-centred locally.
2. **Bullseye measurement** – 96 rays with hysteresis edge detection; the centre is iterated
   until opposite rays agree; rays that disagree with the consensus are dropped; an ellipse is
   fitted to all ring edges → affine shape of the symbol.
3. **Lattice search** – rotation × scale × aspect ratio, scored by *edge alignment* (gradient on
   hexagon borders minus gradient at module centres; the finder area is masked). The best
   hypotheses are ranked by the 20 fixed orientation modules.
4. **Refinement** – affine → perspective → smooth cubic warp (curved labels) → elastic per-module
   correction (±0.45 module).
5. **Sampling** – 7 points per hexagon, global Otsu threshold, local adaptive threshold as fallback.
   All 12 orientations (6 rotations × mirror) are tried; Reed-Solomon decides.
6. **Error correction** – GF(64), polynomial x⁶+x+1; primary 10+10, secondary 2 × (42+20)
   (mode 5: 2 × (34+28)).
7. **Message decoding** – code sets A–E, shifts / latches / lock-in, numeric shift, ECI,
   structured append, then the ISO 15434 / ANSI MH10.8.3 transportation-format parser.

## Notes

* The class-of-service names and country names are a best-effort lookup; the raw numbers are always shown.
* The full `1Z` number is rebuilt as `1Z` + shipper number + last two digits of the service class +
  package reference. It is marked "check digit OK" only when the UPS check digit confirms it.
* Generated symbols and labels are for testing and visualisation. A real shipment needs a tracking number issued by UPS.
* See `NOTICE.txt` for third-party attribution (ZXing tables and Open Sans fonts, Apache-2.0).
