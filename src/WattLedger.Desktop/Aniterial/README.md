# Aniterial icons

[Aniterial](https://github.com/mizorewww/aniterial) by mizorewww supplies the [MIT-licensed](LICENSE.txt) artwork and motion. For each name, the original files are `icons/<name>/icon.png` and `icons/<name>/icon.svg` upstream. Keep the static PNG in this directory and the matching SVG in `svg/`.

Run `node tools/render-aniterial.mjs` from the repository root after updating the SVGs. Set `CHROME` to a local Chromium or Chrome executable if needed. Use a build machine with animations enabled. Only use reviewed, self-contained SVGs. The renderer runs them as inline SVGs in an isolated temporary browser profile.

The renderer finishes the on-load animation, activates the hover selectors, and samples the browser animations at 60 Hz for 800 ms. Each PNG in `motion/` holds 48 frames in eight columns and six rows. Each frame is 96 × 96 pixels. Keep these dimensions in sync with [IconFrames.cs](../IconFrames.cs).

Both desktop applications package the still images and the rendered sheets. Playback requires no browser or network access. With reduced motion enabled the apps load only the static images.
