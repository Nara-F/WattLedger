// Run with Node and a local Chrome/Chromium when the vendored SVGs change.
// Desktop builds use the checked-in sheets and never need a browser.
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = fileURLToPath(new URL('../src/WattLedger.Desktop/Aniterial/', import.meta.url));
const source = join(root, 'svg');
const output = join(root, 'motion');
const scratch = mkdtempSync(join(tmpdir(), 'wattledger-icons-'));
const chrome = process.env.CHROME || 'google-chrome';
mkdirSync(output, { recursive: true });

// Give each frame its own ID scope (some icons use clip paths). Finish the
// one-shot load animation before activating the original hover rules so the
// two nested sets of transforms never play on top of one another.
function render(svg) {
    const markup = svg.replaceAll(':hover', '[data-replay]');
    return `<!DOCTYPE html><meta charset="utf-8">
<style>body{margin:0;display:grid;grid-template-columns:repeat(8,96px)}</style>
<body><template>${markup}</template>
<script>
const template = document.querySelector('template');
for (let i = 0; i < 48; i++) {
    const host = document.body.appendChild(document.createElement('div'));
    const shadow = host.attachShadow({mode:'open'});
    shadow.append(template.content.cloneNode(true));
    const icon = shadow.querySelector('svg');
    icon.style.cssText = 'display:block;width:96px;height:96px;overflow:hidden';
    const animations = () => icon.getAnimations({subtree:true});
    const initial = new Set(animations());
    for (const animation of initial) animation.finish();
    icon.setAttribute('data-replay', '');
    const replay = animations().filter(a => !initial.has(a));
    if (!replay.length) throw Error('No replay animation');
    for (const animation of replay) {
        animation.pause();
        animation.currentTime = i * 1000 / 60;
    }
}
</script>`;
}

try {
    for (const file of readdirSync(source).filter(name => name.endsWith('.svg'))) {
        const page = join(scratch, 'sheet.html');
        writeFileSync(page, render(readFileSync(join(source, file), 'utf8')));
        const png = file.replace(/\.svg$/, '.png');
        execFileSync(chrome, [
            '--headless', '--disable-background-networking', '--disable-extensions',
            '--no-first-run', '--no-default-browser-check', '--hide-scrollbars',
            '--force-device-scale-factor=1', '--default-background-color=00000000',
            '--window-size=768,576', '--user-data-dir=' + join(scratch, 'profile'),
            '--screenshot=' + join(output, png), pathToFileURL(page).href
        ], { timeout: 30000 });
        const data = readFileSync(join(output, png));
        if (data.readUInt32BE(16) !== 768 || data.readUInt32BE(20) !== 576 || data.length < 5000)
            throw Error('Invalid sprite sheet for ' + file);
        console.log(png, data.length);
    }
} finally {
    rmSync(scratch, { recursive: true, force: true });
}
