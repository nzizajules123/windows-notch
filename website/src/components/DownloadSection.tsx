import { Download, ExternalLink, Laptop, Smartphone, Terminal, Apple, Check } from 'lucide-react';
import { PlatformId, PlatformRelease } from '../lib/releases';

interface DownloadSectionProps {
  detected: PlatformId;
  releases: Record<PlatformId, PlatformRelease>;
}

const ORDER: PlatformId[] = ['windows', 'android', 'linux', 'ios'];

function PlatformIcon({ id, className }: { id: PlatformId; className?: string }) {
  switch (id) {
    case 'windows':
      return <Laptop className={className} />;
    case 'android':
      return <Smartphone className={className} />;
    case 'linux':
      return <Terminal className={className} />;
    case 'ios':
      return <Apple className={className} />;
  }
}

const ACCENT: Record<PlatformId, string> = {
  windows: 'from-blue-500 to-cyan-400',
  android: 'from-emerald-500 to-teal-400',
  linux: 'from-amber-500 to-orange-400',
  ios: 'from-fuchsia-500 to-violet-500',
};

export function DownloadSection({ detected, releases }: DownloadSectionProps) {
  // Put the visitor's detected platform first so it's immediately prominent on mobile & desktop
  const sorted = [detected, ...ORDER.filter((p) => p !== detected)];

  return (
    <section id="download" className="border-t border-white/10 bg-gradient-to-b from-white/[0.03] to-transparent py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="mx-auto max-w-2xl text-center">
          <p className="text-xs font-bold tracking-[0.2em] text-emerald-400 uppercase">
            Free &amp; Open Source
          </p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
            Download Notch for any platform you use
          </h2>
          <p className="mt-4 text-base text-slate-400">
            Always pulls the newest verified release straight from GitHub Releases. Built-in auto-updater
            keeps Windows and Android up to date automatically.
          </p>
        </div>

        <div className="mt-12 grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-4">
          {sorted.map((id) => {
            const rel = releases[id];
            const isRecommended = id === detected;
            return (
              <div
                key={id}
                className={`relative flex flex-col justify-between rounded-3xl border p-6 transition ${
                  isRecommended
                    ? 'border-cyan-400/50 bg-gradient-to-b from-cyan-500/10 via-[#101525] to-[#0c101b] shadow-xl shadow-cyan-500/10'
                    : 'border-white/10 bg-[#0e121e]/90 hover:border-white/20'
                }`}
              >
                {isRecommended && (
                  <span className="absolute -top-3 left-5 inline-flex items-center gap-1 rounded-full bg-gradient-to-r from-cyan-400 to-fuchsia-500 px-3 py-0.5 text-[10px] font-bold tracking-wide text-slate-950 uppercase shadow">
                    <Check className="h-3 w-3" /> For Your Device
                  </span>
                )}

                <div>
                  <div className="flex items-center justify-between">
                    <div
                      className={`flex h-11 w-11 items-center justify-center rounded-2xl bg-gradient-to-br ${ACCENT[id]} text-slate-950 shadow-lg`}
                    >
                      <PlatformIcon id={id} className="h-5 w-5" />
                    </div>
                    <span className="rounded-full border border-white/10 bg-white/5 px-2.5 py-0.5 font-mono text-xs font-semibold text-slate-200">
                      {rel.version}
                    </span>
                  </div>

                  <h3 className="mt-5 text-xl font-bold text-white">{rel.name}</h3>
                  <p className="mt-1 text-xs font-medium text-cyan-300/90">{rel.requirements}</p>
                  <p className="mt-2.5 text-xs leading-relaxed text-slate-400">{rel.tagline}</p>
                  <p className="mt-3 text-[11px] leading-relaxed text-slate-500">{rel.installHint}</p>
                </div>

                <div className="mt-6 space-y-2">
                  <a
                    href={rel.downloadUrl}
                    target="_blank"
                    rel="noopener noreferrer"
                    className={`flex w-full items-center justify-center gap-2 rounded-2xl px-4 py-3 text-sm font-bold transition active:scale-[0.98] ${
                      isRecommended
                        ? 'bg-gradient-to-r from-cyan-400 via-violet-500 to-fuchsia-500 text-white shadow-lg shadow-fuchsia-500/25 hover:brightness-110'
                        : 'bg-white text-slate-950 hover:bg-slate-200'
                    }`}
                  >
                    <Download className="h-4 w-4" />
                    Download {rel.name}
                  </a>
                  <div className="flex items-center justify-between px-1 text-[11px] text-slate-500">
                    <span>{rel.sizeLabel}</span>
                    <a
                      href={rel.releaseUrl}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1 text-slate-400 hover:text-white"
                    >
                      Release notes <ExternalLink className="h-3 w-3" />
                    </a>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}
