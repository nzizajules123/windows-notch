import { useState } from 'react';
import { Maximize2, Minimize2, Mic, Music2, Phone, Sparkles, Wifi, Volume2 } from 'lucide-react';
import { AuroraOrb } from './AuroraOrb';

export function HeroNotchStage() {
  const [liveTalk, setLiveTalk] = useState(false);
  const [orbMode, setOrbMode] = useState<'listening' | 'speaking'>('speaking');
  const [maximized, setMaximized] = useState(false);
  const [expanded, setExpanded] = useState(false);

  const toggleLiveTalk = () => {
    setLiveTalk((prev) => {
      const next = !prev;
      if (next) {
        setExpanded(false);
        setOrbMode('speaking');
      }
      return next;
    });
  };

  return (
    <div className="relative mx-auto w-full max-w-4xl">
      {/* Simulated desktop / screen frame */}
      <div className="relative overflow-hidden rounded-3xl border border-white/10 bg-gradient-to-b from-[#131726] via-[#0e111c] to-[#0a0d16] shadow-2xl shadow-black/50">
        {/* Ambient backdrop wallpaper glow */}
        <div
          className="pointer-events-none absolute -top-24 left-1/2 h-72 w-[36rem] -translate-x-1/2 rounded-full opacity-35 blur-3xl transition-all duration-700"
          style={{
            background: liveTalk
              ? 'radial-gradient(circle, rgba(236,72,153,0.45), rgba(56,189,248,0.35), transparent 70%)'
              : 'radial-gradient(circle, rgba(139,92,246,0.4), rgba(217,54,111,0.25), transparent 70%)',
          }}
        />

        {/* Simulated maximized app window titlebar when toggled */}
        <div
          className={`transition-all duration-500 ${
            maximized ? 'opacity-100' : 'pointer-events-none opacity-0'
          } absolute inset-0 border border-white/10 bg-[#181b26]/95`}
        >
          <div className="flex h-10 items-center justify-between border-b border-white/10 bg-[#12151f] px-4 text-xs text-slate-400">
            <div className="flex items-center gap-2">
              <span className="h-2.5 w-2.5 rounded-full bg-rose-500/80" />
              <span className="h-2.5 w-2.5 rounded-full bg-amber-400/80" />
              <span className="h-2.5 w-2.5 rounded-full bg-emerald-400/80" />
              <span className="ml-2 rounded-md bg-white/5 px-2.5 py-0.5 text-[11px] text-slate-300">
                Maximized App Window — Browser / VS Code
              </span>
            </div>
            <span className="hidden text-[11px] text-cyan-300/80 sm:inline">
              Orb shrinks automatically so tabs stay clear
            </span>
          </div>
          <div className="grid grid-cols-3 gap-3 p-6 pt-10 opacity-45">
            <div className="h-24 rounded-xl bg-white/5" />
            <div className="col-span-2 h-24 rounded-xl bg-white/5" />
            <div className="col-span-3 h-28 rounded-xl bg-white/5" />
          </div>
        </div>

        {/* Top-center Notch / Floating Aurora Orb Stage */}
        <div className="relative z-10 flex min-h-[260px] flex-col items-center justify-start px-4 pt-4 pb-6 sm:min-h-[300px]">
          {liveTalk ? (
            /* Pure Aurora Orb ONLY — no dark notch pill, no caption box */
            <div className="flex flex-col items-center">
              <div
                className="transition-all duration-500 ease-out"
                style={{
                  transform: maximized ? 'scale(0.46) translateY(-18px)' : 'scale(1) translateY(0px)',
                  transformOrigin: '50% 15%',
                }}
              >
                <AuroraOrb
                  mode={orbMode}
                  size={122}
                  onClick={toggleLiveTalk}
                  title="Click orb to end live talk"
                />
              </div>
              <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
                <button
                  type="button"
                  onClick={() => setOrbMode(orbMode === 'speaking' ? 'listening' : 'speaking')}
                  className="inline-flex items-center gap-1.5 rounded-full border border-white/15 bg-white/5 px-3.5 py-1.5 text-xs font-medium text-slate-200 backdrop-blur transition hover:bg-white/10"
                >
                  <Sparkles className="h-3.5 w-3.5 text-cyan-300" />
                  Mode: {orbMode === 'speaking' ? 'Speaking' : 'Listening'}
                </button>
                <button
                  type="button"
                  onClick={() => setMaximized((m) => !m)}
                  className="inline-flex items-center gap-1.5 rounded-full border border-white/15 bg-white/5 px-3.5 py-1.5 text-xs font-medium text-slate-200 backdrop-blur transition hover:bg-white/10"
                >
                  {maximized ? <Minimize2 className="h-3.5 w-3.5 text-fuchsia-300" /> : <Maximize2 className="h-3.5 w-3.5 text-fuchsia-300" />}
                  {maximized ? 'Restore Window' : 'Simulate Maximized App'}
                </button>
                <button
                  type="button"
                  onClick={toggleLiveTalk}
                  className="inline-flex items-center gap-1.5 rounded-full border border-rose-500/30 bg-rose-500/15 px-3.5 py-1.5 text-xs font-medium text-rose-200 transition hover:bg-rose-500/25"
                >
                  End Live Talk
                </button>
              </div>
            </div>
          ) : (
            /* Classic Interactive Dynamic Island Pill */
            <div className="flex w-full flex-col items-center">
              <div
                onClick={() => setExpanded((e) => !e)}
                className={`relative cursor-pointer overflow-hidden border border-white/12 bg-[#0d0f16]/95 text-white shadow-2xl shadow-black/70 backdrop-blur-xl transition-all duration-500 ${
                  expanded
                    ? 'w-full max-w-[540px] rounded-[28px] p-4 sm:p-5'
                    : 'h-12 w-[310px] rounded-full px-4 sm:w-[340px]'
                }`}
              >
                <div className="pointer-events-none absolute inset-0 bg-gradient-to-r from-fuchsia-500/15 via-transparent to-cyan-500/15" />
                {!expanded ? (
                  <div className="relative flex h-full items-center justify-between">
                    <div className="flex items-center gap-2.5">
                      <div className="flex h-6 w-6 items-center justify-center rounded-lg bg-gradient-to-br from-fuchsia-500 to-violet-600 shadow-sm">
                        <Music2 className="h-3.5 w-3.5 text-white" />
                      </div>
                      <span className="text-xs font-semibold tracking-tight text-slate-100">9:41</span>
                    </div>
                    {/* Living Eyes */}
                    <div className="flex items-center gap-1.5">
                      <span className="relative h-4 w-3.5 rounded-full bg-white">
                        <span className="absolute left-1 top-1 h-1.5 w-1.5 rounded-full bg-[#0d0f16]" />
                      </span>
                      <span className="relative h-4 w-3.5 rounded-full bg-white">
                        <span className="absolute left-1 top-1 h-1.5 w-1.5 rounded-full bg-[#0d0f16]" />
                      </span>
                    </div>
                    <div className="flex items-center gap-2">
                      <div className="flex h-4 items-end gap-0.5">
                        <span className="animate-eq-1 w-0.5 rounded-full bg-fuchsia-400" />
                        <span className="animate-eq-2 w-0.5 rounded-full bg-cyan-400" />
                        <span className="animate-eq-3 w-0.5 rounded-full bg-violet-400" />
                        <span className="animate-eq-4 w-0.5 rounded-full bg-pink-400" />
                      </div>
                      <span className="text-[11px] font-semibold text-emerald-400">86%</span>
                    </div>
                  </div>
                ) : (
                  <div className="relative space-y-4">
                    <div className="flex items-center justify-between text-xs text-slate-300">
                      <div className="flex items-center gap-2 font-semibold text-white">
                        <span className="h-2 w-2 rounded-full bg-emerald-400" />
                        Notch Island · Phone Linked
                      </div>
                      <div className="flex items-center gap-3 text-slate-400">
                        <Wifi className="h-3.5 w-3.5" />
                        <Volume2 className="h-3.5 w-3.5" />
                        <span>Click pill to collapse</span>
                      </div>
                    </div>
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                      <div className="rounded-2xl border border-white/10 bg-white/5 p-3">
                        <div className="flex items-center gap-2 text-xs font-semibold text-fuchsia-300">
                          <Music2 className="h-4 w-4" /> Now Playing
                        </div>
                        <p className="mt-1.5 text-sm font-semibold text-white">Midnight City</p>
                        <p className="text-xs text-slate-400">Synced karaoke lyrics</p>
                      </div>
                      <div className="rounded-2xl border border-white/10 bg-white/5 p-3">
                        <div className="flex items-center gap-2 text-xs font-semibold text-cyan-300">
                          <Phone className="h-4 w-4" /> Android Link
                        </div>
                        <p className="mt-1.5 text-sm font-semibold text-white">Pixel Connected</p>
                        <p className="text-xs text-slate-400">Say &ldquo;Call Mom&rdquo; from PC</p>
                      </div>
                      <button
                        type="button"
                        onClick={(ev) => {
                          ev.stopPropagation();
                          toggleLiveTalk();
                        }}
                        className="flex flex-col items-start justify-between rounded-2xl border border-fuchsia-400/30 bg-gradient-to-br from-fuchsia-500/20 to-cyan-500/20 p-3 text-left transition hover:from-fuchsia-500/30 hover:to-cyan-500/30"
                      >
                        <div className="flex items-center gap-2 text-xs font-semibold text-white">
                          <Mic className="h-4 w-4 text-cyan-300" /> Live AI Talk
                        </div>
                        <p className="mt-1.5 text-xs text-slate-200">Switch to pure Aurora Orb →</p>
                      </button>
                    </div>
                  </div>
                )}
              </div>

              <div className="mt-6 flex flex-wrap items-center justify-center gap-2.5">
                <button
                  type="button"
                  onClick={toggleLiveTalk}
                  className="inline-flex items-center gap-2 rounded-full bg-gradient-to-r from-fuchsia-500 via-violet-500 to-cyan-500 px-4 py-2 text-xs font-semibold text-white shadow-lg shadow-fuchsia-500/25 transition hover:brightness-110"
                >
                  <Mic className="h-3.5 w-3.5" />
                  Try Live Aurora Voice Orb
                </button>
                <button
                  type="button"
                  onClick={() => setExpanded((e) => !e)}
                  className="inline-flex items-center gap-1.5 rounded-full border border-white/15 bg-white/5 px-4 py-2 text-xs font-medium text-slate-200 transition hover:bg-white/10"
                >
                  {expanded ? 'Collapse Notch' : 'Expand Notch Pill'}
                </button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
