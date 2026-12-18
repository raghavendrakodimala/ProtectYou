# Vendored fonts: provenance

Fonts and icons are served locally from `/fonts/`, never from a CDN, and no font npm package is used (design: Angular "Fonts and icons", OQ-UI-07, SA-01; HLD-6.14; HLD-8.2 "Vendored fonts"; SEC-14). Each `woff2` file below was downloaded once from the official Google Fonts distribution and committed unchanged. An upgrade is a deliberate edit: download again, replace the file, and update its row (version, date, SHA-256).

Download date for every file: 2026-12-16.

## Roboto (text typeface)

- Family: Roboto (Roboto Classic), normal style, static instances.
- Licence: SIL Open Font License 1.1, in `roboto/LICENSE`.
- Licence source: `https://raw.githubusercontent.com/google/fonts/main/ofl/roboto/OFL.txt` (Google Fonts repository; upstream `https://github.com/googlefonts/roboto-classic`).
- Version: Google Fonts release `v51` (the version segment of the file URLs).
- Subset: Google Fonts `latin` subset, `unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329, U+2000-206F, U+20AC, U+2122, U+2191, U+2193, U+2212, U+2215, U+FEFF, U+FFFD`.
- Obtained through the Google Fonts CSS API: `https://fonts.googleapis.com/css2?family=Roboto:wght@400;500;700&display=swap` (static per-weight instances, `latin` block).

| File | Weight | Source URL | SHA-256 |
|---|---|---|---|
| `roboto/roboto-latin-400.woff2` | 400 | `https://fonts.gstatic.com/s/roboto/v51/KFOMCnqEu92Fr1ME7kSn66aGLdTylUAMQXC89YmC2DPNWubEbVmUiAo.woff2` | `425c0713a8176f92273d378599c7eac57de7fafabd4bd0ed457b70eb8f80d371` |
| `roboto/roboto-latin-500.woff2` | 500 | `https://fonts.gstatic.com/s/roboto/v51/KFOMCnqEu92Fr1ME7kSn66aGLdTylUAMQXC89YmC2DPNWub2bVmUiAo.woff2` | `5bcc3aa180e7f26f643cd5b2621cd7c2de193d0661d913a94afd3d4881a7a34b` |
| `roboto/roboto-latin-700.woff2` | 700 | `https://fonts.gstatic.com/s/roboto/v51/KFOMCnqEu92Fr1ME7kSn66aGLdTylUAMQXC89YmC2DPNWuYjalmUiAo.woff2` | `b9d66d1708156f765ada51939bc24ed259dafa69eb631b36e443680fe9e15879` |
| `roboto/LICENSE` | (licence text) | `https://raw.githubusercontent.com/google/fonts/main/ofl/roboto/OFL.txt` | `061402327a96aadb0bfb694a960ed289ecd38d383e396243831ab81feb109c41` |

## Material Symbols Outlined (icons)

- Family: Material Symbols Outlined, one style with fixed axes: `opsz 24`, `wght 400`, `FILL 0`, `GRAD 0` (static instance, ligatures for `mat-icon`).
- Licence: Apache License 2.0, in `material-symbols/LICENSE`.
- Licence source: `https://raw.githubusercontent.com/google/material-design-icons/master/LICENSE` (official Material Symbols repository).
- Version: Google Fonts release `v391` (the version segment of the file URL).
- Subset: full icon glyph set (no subsetting; the fixed axes keep the file small).
- Obtained through the Google Fonts CSS API: `https://fonts.googleapis.com/css2?family=Material+Symbols+Outlined:opsz,wght,FILL,GRAD@24,400,0,0&display=block`.

| File | Axes | Source URL | SHA-256 |
|---|---|---|---|
| `material-symbols/material-symbols-outlined.woff2` | opsz 24, wght 400, FILL 0, GRAD 0 | `https://fonts.gstatic.com/s/materialsymbolsoutlined/v391/kJF1BvYX7BgnkSrUwT8OhrdQw4oELdPIeeII9v6oDMzByHX9rA6RzaxHMPdY43zj-jCxv3fzvRNU22ZXGJpEpjC_1v-p_4MrImHCIJIZrDCvHOej.woff2` | `607e4696b2b3e1c96d08a277ba2e030325b5dd700d1a763bb95fe3192889162c` |
| `material-symbols/LICENSE` | (licence text) | `https://raw.githubusercontent.com/google/material-design-icons/master/LICENSE` | `58d1e17ffe5109a7ae296caafcadfdbe6a7d176f0bc4ab01e12a689b0499d8bd` |

## Verify

From the repository root (PowerShell 7), the T0.09 proof checks that every `woff2` hash appears above:

```powershell
Get-ChildItem src/frontend/public/fonts -Recurse -Filter *.woff2 | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower() + '  ' + $_.Name }
```
