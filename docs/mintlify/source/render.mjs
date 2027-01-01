// Renders video.html and overview.html into the media files of ../site.
//   node render.mjs           everything
//   node render.mjs overview  only the overview images
//   node render.mjs frame 16  one video frame, for a quick look: frame-16.png
import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { mkdir, rm } from 'node:fs/promises';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';

const here = import.meta.dirname;
const site = join(here, '../site');
const media = join(site, 'images/how-it-works');
const FPS = 30;
const WORKERS = 4;
const [what = 'all', at] = process.argv.slice(2);
const scene = (name) => pathToFileURL(join(here, name)).href;

// The program is called by its full path, not looked up in PATH. Set FFMPEG when it is somewhere else.
const ffmpegPath = process.env.FFMPEG ?? ['/usr/local/bin/ffmpeg', '/opt/homebrew/bin/ffmpeg', '/usr/bin/ffmpeg'].find((path) => existsSync(path));
if (what !== 'frame' && !ffmpegPath) {
  throw new Error('ffmpeg was not found. Set the FFMPEG environment variable to its full path.');
}

const ffmpeg = (...args) =>
  new Promise((resolve, reject) => {
    const run = spawn(ffmpegPath, ['-y', '-loglevel', 'error', ...args], { stdio: 'inherit' });
    run.once('error', reject).once('exit', (code) => (code ? reject(new Error(`ffmpeg ended with ${code}`)) : resolve()));
  });

const openVideo = async (browser) => {
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1.5 });
  await page.goto(scene('video.html'));
  await page.waitForFunction(() => window.READY);
  return page;
};

if (what === 'frame') {
  const browser = await chromium.launch();
  const page = await openVideo(browser);
  await page.evaluate((t) => window.seek(t), Number(at));
  await page.screenshot({ path: `frame-${at}.png` });
  await browser.close();
}

if (what === 'all' || what === 'overview') {
  const browser = await chromium.launch();
  for (const theme of ['light', 'dark']) {
    const page = await browser.newPage({ viewport: { width: 1200, height: 640 }, deviceScaleFactor: 2 });
    await page.goto(`${scene('overview.html')}#${theme}`);
    await page.waitForFunction(() => window.READY);
    await page.screenshot({ path: join(here, `overview-${theme}.png`) });
    await ffmpeg('-i', join(here, `overview-${theme}.png`), '-quality', '86', join(media, `overview-${theme}.webp`));
    await rm(join(here, `overview-${theme}.png`));
  }
  await browser.close();
}

if (what === 'all' || what === 'video') {
  const frames = join(here, 'frames');
  await rm(frames, { recursive: true, force: true });
  await mkdir(frames);
  await mkdir(join(site, 'videos'), { recursive: true });
  let total = 0;
  await Promise.all(
    Array.from({ length: WORKERS }, async (_, worker) => {
      const browser = await chromium.launch();
      const page = await openVideo(browser);
      total = Math.round((await page.evaluate(() => window.DURATION)) * FPS);
      for (let frame = worker; frame < total; frame += WORKERS) {
        await page.evaluate((t) => window.seek(t), frame / FPS);
        await page.screenshot({ path: join(frames, `${String(frame).padStart(5, '0')}.jpg`), type: 'jpeg', quality: 95 });
      }
      await browser.close();
    }),
  );
  const input = ['-framerate', String(FPS), '-i', join(frames, '%05d.jpg')];
  await ffmpeg(...input, '-c:v', 'libx264', '-preset', 'slow', '-crf', '26', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', join(site, 'videos/how-it-works.mp4'));
  await ffmpeg('-i', join(frames, '00000.jpg'), '-quality', '86', join(media, 'video-poster.webp'));
  await rm(frames, { recursive: true, force: true });
  console.log(`${total} frames rendered`);
}
