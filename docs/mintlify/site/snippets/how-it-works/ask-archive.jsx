export const AskArchive = ({ images = '/images/how-it-works/photos' }) => {
  const questions = [
    {
      ask: 'Which Italian cities have I photographed?',
      call: 'search_photos(location: "Italia")',
      found: '11 photos',
      answer: 'You have photos from three cities in Italy: nine from Arezzo, one from Firenze, and one from Venezia.',
      shots: [
        ['dsc-1770', 'Arezzo, 22 October 2008'],
        ['dsc03467', 'Firenze, 14 December 2005'],
        ['img-1979', 'Venezia, 3 June 2025'],
      ],
    },
    {
      ask: 'What did I take within 200 m of 43.4684, 11.8815?',
      call: 'find_near_location(latitude: 43.4684, longitude: 11.8815, radiusKm: 0.2)',
      found: '3 photos',
      answer: 'Three photos, all from the same afternoon in Arezzo.',
      shots: [
        ['dsc00001', 'At this point'],
        ['dji-01733', '8 m away'],
        ['img-0747', '107 m away'],
      ],
    },
    {
      ask: 'Show me the Arezzo album.',
      call: 'view_photos_by_album_name(albumName: "Italia-Arezzo")',
      found: 'the first 6 of 9 photos',
      answer: 'Here are the first six photos of the album, in the order you took them.',
      shots: [
        ['gopr7497', '16:28'],
        ['dji-01732', '16:29'],
        ['gopr7496', '16:38'],
        ['dji-01733', '16:43'],
        ['dsc00001', '16:44'],
        ['img-0747', '16:46'],
      ],
    },
    {
      ask: 'How many photos do I have from each year?',
      call: 'get_statistics(groupBy: "year")',
      found: 'counts for 5 years',
      answer: 'Most of your photos are from 2008.',
      years: [
        [2005, 2],
        [2008, 10],
        [2012, 1],
        [2015, 2],
        [2025, 1],
      ],
    },
  ];

  const timer = useRef(null);
  const [picked, setPicked] = useState(0);
  const [done, setDone] = useState(2);

  useEffect(() => () => clearInterval(timer.current), []);

  const choose = (index) => {
    clearInterval(timer.current);
    setPicked(index);
    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    let step = 0;
    setDone(0);
    timer.current = setInterval(() => {
      step += 1;
      setDone(step);
      if (step === 2) clearInterval(timer.current);
    }, 600);
  };

  const item = questions[picked];

  return (
    <div className="pcli not-prose">
      <div className="pcli-box">
        <div className="pcli-ask">
          <div className="pcli-asks" role="group" aria-label="Choose a question">
            {questions.map((question, index) => (
              <button key={question.ask} type="button" aria-pressed={picked === index} onClick={() => choose(index)}>
                {question.ask}
              </button>
            ))}
            <p className="pcli-note">
              The tool results are real, from the sample archive. The wording of the answer depends on your assistant.
            </p>
          </div>
          <div className="pcli-chat" aria-live="polite">
            <p className="pcli-said">{item.ask}</p>
            <div className="pcli-call" data-off={done < 1}>
              <code>{item.call}</code>
              <small>photo-cli returned {item.found}</small>
            </div>
            <p data-off={done < 2}>{item.answer}</p>
            {item.shots && (
              <div className="pcli-shots" data-off={done < 2}>
                {item.shots.map(([image, caption]) => (
                  <figure key={image}>
                    <img src={`${images}/${image}.webp`} alt={`Archived photo, ${caption}`} />
                    <figcaption>{caption}</figcaption>
                  </figure>
                ))}
              </div>
            )}
            {item.years && (
              <div className="pcli-years" data-off={done < 2}>
                {item.years.map(([year, count]) => (
                  <div key={year}>
                    <span>{year}</span>
                    <i style={{ width: `${count * 10}%` }} />
                    <b>{count}</b>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
