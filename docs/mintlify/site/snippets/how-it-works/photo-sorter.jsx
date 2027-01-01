export const PhotoSorter = ({ images = '/images/how-it-works/photos' }) => {
  // [original path, image, taken date, country, city, archived file name]
  const photos = [
    ['DSC_5727.jpg', 'dsc-5727', '2005/08/13', 'Kenya', 'Barut ward', '2005.08.13_09.47.23-5842c73c….jpg'],
    ['Italy album/DSC03467.jpg', 'dsc03467', '2005/12/14', 'Italia', 'Firenze', '2005.12.14_14.39.47-03cb14d5….jpg'],
    ['Italy album/IMG_2371.jpg', 'img-2371', '2008/07/16', null, null, '2008.07.16_11.33.20-90d83586….jpg'],
    ['Italy album/GOPR7497.jpg', 'gopr7497', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.28.39-5d66eec5….jpg'],
    ['Italy album/DJI_01732.jpg', 'dji-01732', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.29.49-629b0b14….jpg'],
    ['Italy album/GOPR7496.jpg', 'gopr7496', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.38.20-620d2333….jpg'],
    ['Italy album/DJI_01733.jpg', 'dji-01733', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.43.21-3b0a3215….jpg'],
    ['Italy album/DSC00001.JPG', 'dsc00001', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.44.01-d470205a….jpg'],
    ['Italy album/IMG_0747.JPG', 'img-0747', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.46.53-f670f2bb….jpg'],
    ['Italy album/DSC_1771.JPG', 'dsc-1771', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.52.15-6b89a245….jpg'],
    ['Italy album/DSC_1769.JPG', 'dsc-1769', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_16.55.37-dd42edcd….jpg'],
    ['Italy album/DSC_1770.JPG', 'dsc-1770', '2008/10/22', 'Italia', 'Arezzo', '2008.10.22_17.00.07-a0ab699f….jpg'],
    ['Italy album/DSC_1770_(same).jpg', 'dsc-1770', '2008/10/22', 'Italia', 'Arezzo', null],
    ['GOPR6742.jpg', 'gopr6742', '2012/06/22', 'United Kingdom', null, '2012.06.22_19.52.31-bb649a18….jpg'],
    ['Spain Journey/DSC_1807.jpg', 'dsc-1807', '2015/04/10', 'España', 'Madrid', '2015.04.10_20.12.23-3907fc96….jpg'],
    ['Spain Journey/DSC_1808.jpg', 'dsc-1808', '2015/04/10', 'España', 'Madrid', '2015.04.10_20.12.23-9f4e6d35….jpg'],
    ['Italy album/IMG_1979.HEIC', 'img-1979', '2025/06/03', 'Italia', 'Venezia', '2025.06.03_13.53.36-8a45af72….heic'],
    ['Spain Journey/IMG_5397.jpg', 'img-5397', null, null, null, 'cf756397….jpg'],
  ];
  const twin = 11; // DSC_1770.JPG, the photo that DSC_1770_(same).jpg repeats
  const duplicate = 12;
  const pile = [13, 7, 0, 16, 10, 3, 14, 5, 12, 17, 8, 2, 6, 15, 11, 1, 9, 4]; // the order of the "Before" view
  const views = [
    ['before', 'Before'],
    ['date', 'By date'],
    ['place', 'By place'],
  ];

  const canvas = useRef(null);
  const touched = useRef(false);
  const settle = useRef(null);
  const [width, setWidth] = useState(680);
  const [view, setView] = useState('before');
  const [moving, setMoving] = useState(false);
  const [picked, setPicked] = useState(twin);

  // The photos move only when the view changes, not when the window is resized.
  const show = (id) => {
    clearTimeout(settle.current);
    setMoving(true);
    setView(id);
    settle.current = setTimeout(() => setMoving(false), 1000);
  };

  useEffect(() => {
    const node = canvas.current;
    const resize = new ResizeObserver(() => setWidth(node.clientWidth));
    resize.observe(node);
    // Sort the photos once by itself when the element is first seen, unless the reader was faster.
    let timer;
    const seen = new IntersectionObserver(
      (entries) => {
        if (!entries.some((entry) => entry.isIntersecting)) return;
        seen.disconnect();
        if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
        timer = setTimeout(() => !touched.current && show('date'), 1600);
      },
      { threshold: 0.6 },
    );
    seen.observe(node);
    return () => {
      resize.disconnect();
      seen.disconnect();
      clearTimeout(timer);
      clearTimeout(settle.current);
    };
  }, []);

  const columns = width >= 600 ? 7 : width >= 440 ? 5 : 4;
  const gap = width >= 440 ? 10 : 8;
  const cell = (width - gap * (columns - 1)) / columns;
  const tall = cell * 0.75;

  const groupOf = (photo, by) => {
    if (by === 'date') return photo[2] ? [photo[2].slice(0, 4), ''] : ['No date', ''];
    if (!photo[3]) return ['No GPS', ''];
    return [photo[4] || photo[3], photo[4] ? photo[3] : ''];
  };

  const arrange = (by) => {
    const spots = [];
    const labels = [];
    if (by === 'before') {
      const across = width >= 600 ? 6 : width >= 440 ? 5 : 4;
      const slot = width / across;
      const size = slot - 16;
      const step = size * 0.75 + 34;
      pile.forEach((index, place) => {
        const wobble = ((place * 37) % 11) - 5;
        spots[index] = {
          x: (place % across) * slot + 8 + wobble * 0.6,
          y: Math.floor(place / across) * step + ((place * 23) % 9),
          size,
          turn: wobble,
        };
      });
      return { spots, labels, height: Math.ceil(pile.length / across) * step + 4 };
    }
    const groups = [];
    photos.forEach((photo, index) => {
      if (index === duplicate) return;
      const [name, note] = groupOf(photo, by);
      const group = groups.find((candidate) => candidate.name === name);
      if (group) group.items.push(index);
      else groups.push({ name, note, items: [index] });
    });
    if (by === 'place') {
      const order = ['Arezzo', 'Firenze', 'Venezia', 'Madrid', 'Barut ward', 'United Kingdom', 'No GPS'];
      groups.sort((a, b) => order.indexOf(a.name) - order.indexOf(b.name));
    }
    const head = 42;
    let column = 0;
    let top = 0;
    let shelf = 0;
    groups.forEach((group) => {
      const across = Math.min(group.items.length, 5, columns);
      const height = head + Math.ceil(group.items.length / across) * (tall + gap) + 10;
      if (column + across > columns) {
        column = 0;
        top += shelf;
        shelf = 0;
      }
      labels.push({
        name: group.name,
        note: group.note || (group.items.length === 1 ? '1 photo' : `${group.items.length} photos`),
        x: column * (cell + gap),
        y: top,
        width: across * (cell + gap) - gap,
      });
      group.items.forEach((index, place) => {
        spots[index] = {
          x: (column + (place % across)) * (cell + gap),
          y: top + head + Math.floor(place / across) * (tall + gap),
          size: cell,
          turn: 0,
        };
      });
      column += across;
      shelf = Math.max(shelf, height);
    });
    spots[duplicate] = { ...spots[twin], gone: true };
    return { spots, labels, height: top + shelf - 10 };
  };

  const layouts = { before: arrange('before'), date: arrange('date'), place: arrange('place') };
  const height = Math.max(layouts.before.height, layouts.date.height, layouts.place.height);
  const photo = photos[picked];
  const captions = {
    before: '18 photos from cameras and phones. The file names tell you nothing about when or where.',
    date: 'photo-cli archive files every photo by the date it was taken. One photo is an exact duplicate, so 17 are stored.',
    place: 'With --auto-reverse-geocode-album, every country and city becomes an album in the database. The files stay in their date folders.',
  };
  const trace = () => {
    if (view === 'before') return 'Select any photo to see where it goes.';
    if (picked === duplicate) return 'skipped, same content as DSC_1770.JPG';
    if (view === 'date') return `${photo[2] || 'no-photo-taken-date'}/${photo[5]}`;
    if (!photo[3]) return 'no GPS position, so no address album';
    return `albums: ${photo[4] ? `${photo[3]}-${photo[4]}, ${photo[3]}, ${photo[4]}` : photo[3]}`;
  };

  return (
    <div className="pcli not-prose">
      <div className="pcli-box">
        <div className="pcli-bar">
          <div className="pcli-switch" role="group" aria-label="Arrange the photos">
            {views.map(([id, label]) => (
              <button
                key={id}
                type="button"
                aria-pressed={view === id}
                onClick={() => {
                  touched.current = true;
                  show(id);
                }}
              >
                {label}
              </button>
            ))}
          </div>
        </div>
        <div className="pcli-stage">
          <div className={moving ? 'pcli-canvas pcli-moving' : 'pcli-canvas'} ref={canvas} style={{ height }}>
            {['date', 'place'].map((by) =>
              layouts[by].labels.map((label) => (
                <div
                  key={by + label.name}
                  className="pcli-group"
                  aria-hidden={view !== by}
                  style={{ left: label.x, top: label.y, width: label.width, opacity: view === by ? 1 : 0 }}
                >
                  <b>{label.name}</b>
                  {label.name !== 'United Kingdom' && <small>{label.note}</small>}
                </div>
              )),
            )}
            {photos.map(([path, image], index) => {
              const spot = layouts[view].spots[index];
              const name = path.split('/').pop();
              return (
                <button
                  key={path}
                  type="button"
                  className="pcli-print"
                  aria-label={name}
                  aria-pressed={picked === index}
                  aria-hidden={spot.gone ? true : undefined}
                  tabIndex={spot.gone ? -1 : 0}
                  onClick={() => {
                    touched.current = true;
                    setPicked(index);
                  }}
                  style={{
                    width: spot.size,
                    transform: `translate(${spot.x}px, ${spot.y}px) rotate(${spot.turn}deg)`,
                    opacity: spot.gone ? 0 : 1,
                    pointerEvents: spot.gone ? 'none' : 'auto',
                  }}
                >
                  <img src={`${images}/${image}.webp`} alt="" draggable={false} />
                  <span style={{ opacity: view === 'before' ? 1 : 0 }}>{name}</span>
                </button>
              );
            })}
          </div>
        </div>
        <div className="pcli-foot" aria-live="polite">
          <p>{captions[view]}</p>
          <p className="pcli-trace">
            <b>{photo[0].split('/').pop()}</b> {view === 'before' ? '' : '→ '}
            {trace()}
          </p>
        </div>
      </div>
    </div>
  );
};
