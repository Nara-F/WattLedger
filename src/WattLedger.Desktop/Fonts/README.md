# Desktop fonts

WattLedger bundles two application-local font families. They are renamed, static subsets of the upstream designs. Both the originals and the derived fonts are licensed under the SIL Open Font License 1.1. Include both license files when redistributing the fonts.

| Family | Source at the pinned Google Fonts revision | License |
| --- | --- | --- |
| Ledger Sans | [Inter 4.001](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/inter/Inter%5Bopsz%2Cwght%5D.ttf) | [Inter-OFL.txt](Inter-OFL.txt) |
| Ledger Han | [Noto Sans SC 2.004](https://github.com/google/fonts/blob/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/notosanssc/NotoSansSC%5Bwght%5D.ttf) | [NotoSansSC-OFL.txt](NotoSansSC-OFL.txt) |

Both desktop applications load Regular (400) and SemiBold (600) without installing them on the system. Ledger Sans uses Inter's tabular numerals as its default digits so timer and measurement columns remain stable. Ledger Han covers the application's Chinese labels. Retain a system fallback for other languages, names and user-supplied text.

## Refreshing the subsets

Use FontTools 4.61.1 and the variable TrueType sources linked above. Check the downloaded files against these SHA-256 hashes before rebuilding.

```text
29160a80ff49ddcab2c97711247e08b1fab27a484a329ce8b813d820dc559031  Inter[opsz,wght].ttf
a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da  NotoSansSC[wght].ttf
```

1. Collect code points at or above U+0020 from the UTF-8 source files in `src` with extensions `.cs`, `.xaml`, `.axaml` and `.json`. Skip `bin` and `obj`.
2. For Inter, map the ten ASCII digits to the alternate glyphs from its `tnum` substitution in each Unicode character map. Keep the collected characters and ranges U+0020–024F, U+0300–036F, U+2000–206F, U+20A0–20CF and U+2190–22FF. For Noto Sans SC, keep U+0020, U+3000–303F, U+FF01–FF5F and the collected characters at or above U+2E80.
3. Use `fontTools.subset` with the default layout features plus `tnum` and `pnum`. Keep the English name records including copyright and license information. Set `recalcTimestamp=False` when loading and saving.
4. Use `fontTools.varLib.instancer.instantiateVariableFont` with `wght=400` and `wght=600`, and fix Inter's `opsz` at 14. Remove the variable style attributes table (`STAT`). Update the family, subfamily, full, unique and PostScript names for the derived families, including name IDs 16 and 17. Set the weight class and style flags to match each face.
5. Verify that the two families together cover all collected characters in each weight and that the digits have the same advance width. Check both themes and languages in the desktop apps. Repeat when adding Chinese translations.
