# "How it works" page for photocli.com

An interactive overview of photo-cli for the Mintlify site in [photo-cli/docs](https://github.com/photo-cli/docs).

## Add it to the docs site

1. Copy everything in `site/` into the root of the docs repository. The folders match.
2. Add `"how-it-works"` to the `Get Started` pages in `docs.json`, after `"index"`.
3. Run `mint dev` and open `/how-it-works`.

To show one element on another page, import it there. It needs no props:

```mdx
import { PhotoSorter } from '/snippets/how-it-works/photo-sorter.jsx';

<PhotoSorter />
```

## What is in `site/`

| File | What it shows |
|---|---|
| `how-it-works.mdx` | The page that holds everything below |
| `snippets/how-it-works/photo-sorter.jsx` | The 18 sample photos, sorted by date or by place |
| `snippets/how-it-works/photo-journey.jsx` | How one photo gets its new path, for `archive` and `copy`, with the duplicate, no GPS and no date cases |
| `snippets/how-it-works/ask-archive.jsx` | Example questions, the MCP tool each one calls, and what it returns |
| `how-it-works.css` | Styles of the three elements, light and dark |
| `videos/how-it-works.mp4` | A 39-second video without sound (1920x1080) |
| `images/how-it-works/` | Overview diagram (light and dark), video poster, web copies of the sample photos |

Mintlify extracts each snippet from its file, so every component keeps its data and helpers inside one exported arrow function.

File names, dates, coordinates and hashes come from running `archive` on `docs/test-photographs`. Addresses and `copy` names come from the samples in the main README.

## Change the video or the diagram

The scenes are HTML pages in `source/`. You need Node.js 22 and `ffmpeg`. If `ffmpeg` is not in `/usr/local/bin`, `/opt/homebrew/bin` or `/usr/bin`, set the `FFMPEG` environment variable to its full path.

```bash
cd docs/mintlify/source
npm install
npx playwright install chromium
npm run render
```

`node render.mjs overview` renders only the diagram. `node render.mjs frame 16` saves one video frame, here at 16 seconds.
