export const PhotoJourney = ({ images = '/images/how-it-works/photos' }) => {
  const cases = [
    {
      label: 'Typical photo',
      file: 'Italy album/DSC_1770.JPG',
      image: 'dsc-1770',
      when: '22 October 2008, 17:00:07',
      gps: '43.4645, 11.8815',
      address: 'Italia, Arezzo',
      hash: 'a0ab699f5f99fce8ff49163e87c7590c2c9a66eb',
      archive: {
        path: [['when', '2008/10/22/2008.10.22_17.00.07'], ['', '-'], ['hash', 'a0ab699f5f99fce8ff49163e87c7590c2c9a66eb'], ['', '.jpg']],
        result: 'Copied, verified, and saved in photo-cli.sqlite3',
      },
      copy: {
        path: [['when', '2005.12.14-2025.06.03'], ['', '-Italy album/'], ['when', '2008.10.22_17.00.07'], ['', '-'], ['where', 'Italia-Arezzo'], ['', '-1.jpg']],
        result: 'Copied, verified, and listed in photo-cli-report.csv',
        note: 'Two photos would get the same name here, so copy numbers them.',
      },
    },
    {
      label: 'Live Photo',
      file: 'Italy album/IMG_1979.HEIC',
      image: 'img-1979',
      when: '3 June 2025, 13:53:36',
      gps: '45.4332, 12.3246',
      address: 'Italia, Venezia',
      hash: '8a45af72730474e22582afbe72f53685d705a72c',
      archive: {
        path: [['when', '2025/06/03/2025.06.03_13.53.36'], ['', '-'], ['hash', '8a45af72730474e22582afbe72f53685d705a72c'], ['', '.heic']],
        result: 'Copied with its video, IMG_1979.mov',
        note: 'The video is a companion file. It gets the same name with the .mov extension.',
      },
      copy: {
        path: [['when', '2005.12.14-2025.06.03'], ['', '-Italy album/'], ['when', '2025.06.03_13.53.36'], ['', '-'], ['where', 'Italia-Venezia'], ['', '.heic']],
        result: 'Copied with its video, IMG_1979.mov',
        note: 'The video is a companion file. It gets the same name with the .mov extension.',
      },
    },
    {
      label: 'Duplicate',
      file: 'Italy album/DSC_1770_(same).jpg',
      image: 'dsc-1770',
      when: '22 October 2008, 17:00:07',
      gps: '43.4645, 11.8815',
      address: 'Italia, Arezzo',
      hash: 'a0ab699f5f99fce8ff49163e87c7590c2c9a66eb',
      archive: {
        path: null,
        result: 'Skipped, the archive already holds this photo',
        note: 'The SHA-1 hash equals the one of DSC_1770.JPG, so the two files are identical whatever their names are.',
      },
      copy: {
        path: [['when', '2005.12.14-2025.06.03'], ['', '-Italy album/'], ['when', '2008.10.22_17.00.07'], ['', '-'], ['where', 'Italia-Arezzo'], ['', '-2.jpg']],
        result: 'Copied, verified, and listed in photo-cli-report.csv',
        note: 'copy keeps every photo, duplicates included, and numbers equal names.',
      },
    },
    {
      label: 'No GPS',
      file: 'Italy album/IMG_2371.jpg',
      image: 'img-2371',
      when: '16 July 2008, 11:33:20',
      gps: null,
      address: null,
      hash: '90d835861e1aa3c829e3ab28a7f01ec3a090f664',
      archive: {
        path: [['when', '2008/07/16/2008.07.16_11.33.20'], ['', '-'], ['hash', '90d835861e1aa3c829e3ab28a7f01ec3a090f664'], ['', '.jpg']],
        result: 'Copied, verified, and saved without an address',
      },
      copy: {
        path: [['', 'Italy album/no-address/IMG_2371.jpg']],
        result: 'Copied into a no-address folder',
        note: 'You choose what copy does with these photos. This example uses --no-coordinate InSubFolder.',
      },
    },
    {
      label: 'No date or GPS',
      file: 'Spain Journey/IMG_5397.jpg',
      image: 'img-5397',
      when: null,
      gps: null,
      address: null,
      hash: 'cf756397cc3ca81b2650c8801fd64e172504015a',
      archive: {
        path: [['', 'no-photo-taken-date/'], ['hash', 'cf756397cc3ca81b2650c8801fd64e172504015a'], ['', '.jpg']],
        result: 'Copied, verified, and kept in its own folder',
      },
      copy: {
        path: [['', 'Spain Journey/no-address-and-no-photo-taken-date/IMG_5397.jpg']],
        result: 'Copied into its own folder',
        note: 'You choose what copy does with these photos. This example uses --no-taken-date InSubFolder.',
      },
    },
  ];

  const total = 5;
  const timer = useRef(null);
  const [picked, setPicked] = useState(0);
  const [mode, setMode] = useState('archive');
  const [done, setDone] = useState(total);

  useEffect(() => () => clearInterval(timer.current), []);

  const play = () => {
    clearInterval(timer.current);
    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      setDone(total);
      return;
    }
    let step = 0;
    setDone(0);
    timer.current = setInterval(() => {
      step += 1;
      setDone(step);
      if (step === total) clearInterval(timer.current);
    }, 550);
  };

  const photo = cases[picked];
  const outcome = photo[mode];
  const archive = mode === 'archive';
  const steps = [
    ['when', 'Read the date taken', photo.when || 'No date in this photo'],
    ['gps', 'Read the GPS position', photo.gps || 'No position in this photo'],
    [archive ? '' : 'where', 'Look up the address', photo.address || 'Nothing to look up'],
    [archive ? 'hash' : '', 'Hash the content (SHA-1)', photo.hash],
    ['', 'Store the result', outcome.result],
  ];
  // A part of the path appears with the step that its value comes from.
  const after = { when: 1, where: 3, hash: 4, '': 5 };

  return (
    <div className="pcli not-prose">
      <div className="pcli-box">
        <div className="pcli-picks" role="group" aria-label="Choose a photo">
          {cases.map((item, index) => (
            <button
              key={item.file}
              type="button"
              aria-pressed={picked === index}
              onClick={() => {
                setPicked(index);
                play();
              }}
            >
              <img src={`${images}/${item.image}.webp`} alt="" />
              {item.label}
            </button>
          ))}
        </div>
        <div className="pcli-trip">
          <div className="pcli-shot">
            <img src={`${images}/${photo.image}.webp`} alt={`The sample photo ${photo.file}`} />
            <code>{photo.file}</code>
          </div>
          <ol className="pcli-steps">
            {steps.map(([kind, label, value], index) => (
              <li key={label} data-k={kind} data-off={done <= index}>
                <div>
                  <small>{label}</small>
                  <b>{value}</b>
                </div>
              </li>
            ))}
          </ol>
        </div>
        <div className="pcli-dest">
          <div className="pcli-bar" style={{ padding: 0 }}>
            <p style={{ fontWeight: 600 }}>{outcome.path ? 'New path' : 'No new file'}</p>
            <div className="pcli-switch" role="group" aria-label="Command">
              {['archive', 'copy'].map((id) => (
                <button key={id} type="button" aria-pressed={mode === id} onClick={() => setMode(id)}>
                  {id}
                </button>
              ))}
            </div>
          </div>
          <p className="pcli-path">
            {outcome.path ? (
              outcome.path.map(([kind, text], index) => (
                <span key={index} data-k={kind} data-off={done < after[kind]}>
                  {text}
                </span>
              ))
            ) : (
              <span data-off={done < total}>{photo.file.split('/').pop()} is not copied.</span>
            )}
          </p>
          <p className="pcli-note">
            {outcome.note ||
              (archive
                ? 'archive always uses this layout, so you can add more photos to the same folder later.'
                : 'This is one of many copy layouts. You choose the folders and the naming style.')}
          </p>
        </div>
      </div>
    </div>
  );
};
