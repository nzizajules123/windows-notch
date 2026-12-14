import { useState } from 'react';
import { X, ZoomIn } from 'lucide-react';

interface Shot {
  src: string;
  title: string;
  caption: string;
}

const SHOTS: Shot[] = [
  {
    src: './screenshots/6-control.png',
    title: 'Control Center & Live Talk',
    caption: 'Quick toggles for gestures, voice AI, phone link, weather sky, and focus breaks.',
  },
  {
    src: './screenshots/8-lyrics-stage.png',
    title: 'Synced Karaoke Lyrics Stage',
    caption: 'Real-time synced lyrics glowing right inside the Dynamic Island while music plays.',
  },
  {
    src: './screenshots/3-media.png',
    title: 'Ambient Media Player',
    caption: 'Artwork-tinted frosted glass with playback controls and YouTube search.',
  },
  {
    src: './screenshots/10-chats.png',
    title: 'Unified Chat Replies',
    caption: 'Read and reply to WhatsApp, Instagram, and Telegram messages straight from the notch.',
  },
  {
    src: './screenshots/15-standby.png',
    title: 'StandBy Privacy Clock',
    caption: 'Full-screen ambient clock and live weather sky when you step away.',
  },
  {
    src: './screenshots/5-shelf.png',
    title: 'Smart File Shelf',
    caption: 'Screenshots fly into the notch automatically — drag and drop them into any app.',
  },
];

export function ScreenshotsGallery() {
  const [active, setActive] = useState<Shot | null>(null);

  return (
    <section id="gallery" className="py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-2xl">
          <p className="text-xs font-bold tracking-[0.2em] text-violet-400 uppercase">
            Real Screenshots
          </p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
            Crafted for everyday flow
          </h2>
          <p className="mt-4 text-base text-slate-400">
            Click any screenshot to inspect it up close.
          </p>
        </div>

        <div className="mt-10 grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-3">
          {SHOTS.map((shot) => (
            <button
              key={shot.src}
              type="button"
              onClick={() => setActive(shot)}
              className="group flex flex-col overflow-hidden rounded-3xl border border-white/10 bg-white/[0.03] text-left transition hover:border-white/25 hover:bg-white/[0.05]"
            >
              <div className="relative aspect-[16/10] w-full overflow-hidden bg-slate-950/80 p-3">
                <img
                  src={shot.src}
                  alt={shot.title}
                  loading="lazy"
                  className="h-full w-full rounded-xl object-contain transition duration-500 group-hover:scale-[1.03]"
                />
                <span className="absolute right-4 top-4 flex h-8 w-8 items-center justify-center rounded-full bg-black/60 text-white opacity-0 backdrop-blur transition group-hover:opacity-100">
                  <ZoomIn className="h-4 w-4" />
                </span>
              </div>
              <div className="p-4">
                <h3 className="text-sm font-semibold text-white">{shot.title}</h3>
                <p className="mt-1 text-xs leading-relaxed text-slate-400">{shot.caption}</p>
              </div>
            </button>
          ))}
        </div>
      </div>

      {active && (
        <div
          onClick={() => setActive(null)}
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/85 p-4 backdrop-blur-md"
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="relative max-h-[90vh] w-full max-w-4xl overflow-hidden rounded-3xl border border-white/15 bg-[#0f1320] p-4 shadow-2xl"
          >
            <button
              type="button"
              onClick={() => setActive(null)}
              aria-label="Close preview"
              className="absolute right-4 top-4 z-10 flex h-9 w-9 items-center justify-center rounded-full bg-white/10 text-white transition hover:bg-white/20"
            >
              <X className="h-4 w-4" />
            </button>
            <img
              src={active.src}
              alt={active.title}
              className="max-h-[70vh] w-full rounded-2xl object-contain"
            />
            <div className="mt-3 px-2">
              <h3 className="text-base font-bold text-white">{active.title}</h3>
              <p className="mt-1 text-xs text-slate-400">{active.caption}</p>
            </div>
          </div>
        </div>
      )}
    </section>
  );
}
