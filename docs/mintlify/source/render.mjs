// Renders video.html and overview.html into the media files of ../site.
//   node render.mjs           everything
//   node render.mjs overview  only the overview images
//   node render.mjs frame 16  one video frame, for a quick look: frame-16.png
import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { mkdir, readFile, rm } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { chromium } from 'playwright';

const here = import.meta.dirname;
const site = join(here, '../site');
const media = join(site, 'images/how-it-works');
const FPS = 30;
const WORKERS = 4;
const [what = 'all', at] = process.argv.slice(2);

const types = { '.html': 'text/html', '.css': 'text/css', '.svg': 'image/svg+xml', '.webp': 'image/webp', '.woff2': 'font/woff2' };
const server = createServer(async (request, response) => {
  const path = normalize(decodeURIComponent(new URL(request.url, 'http://localhost').pathname));
  const file = path === '/icon.svg' ? join(here, 'icon.svg') : path.startsWith('/site/') ? join(site, path.slice(6)) : join(here, path);
  try {
    const body = await readFile(file);
    response.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(body);
  } catch {
    response.writeHead(404).end();
  }
}).listen(0, '127.0.0.1');
await new Promise((resolve) => server.once('listening', resolve));
const origin = `http://127.0.0.1:${server.address().port}`;

const ffmpeg = (...args) =>
  new Promise((resolve, reject) => {
    const run = spawn('ffmpeg', ['-y', '-loglevel', 'error', ...args], { stdio: 'inherit' });
    run.once('error', reject).once('exit', (code) => (code ? reject(new Error(`ffmpeg ended with ${code}`)) : resolve()));
  });

const openVideo = async (browser) => {
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1.5 });
  await page.goto(`${origin}/video.html`);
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
    await page.goto(`${origin}/overview.html#${theme}`);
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
server.close();
