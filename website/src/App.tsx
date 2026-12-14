import { useEffect, useState } from 'react';
import {
  Camera,
  CalendarClock,
  Download,
  Github,
  Hand,
  Laptop,
  Menu,
  Music2,
  PhoneCall,
  ShieldCheck,
  Smartphone,
  Sparkles,
  Terminal,
  Apple,
  X,
} from 'lucide-react';
import {
  DEFAULT_RELEASES,
  detectPlatform,
  fetchLatestReleases,
  PlatformId,
  PlatformRelease,
} from './lib/releases';
import { HeroNotchStage } from './components/HeroNotchStage';
import { LiveCameraDemo } from './components/LiveCameraDemo';
import { CrossDeviceDemo } from './components/CrossDeviceDemo';
import { ScreenshotsGallery } from './components/ScreenshotsGallery';
import { DownloadSection } from './components/DownloadSection';

const FEATURES = [
  {
    icon: Sparkles,
    title: 'Pure Liquid-Aurora Voice Orb',
    desc: 'During live AI voice chat, the dark notch hides completely and floats a glowing aurora orb that auto-shrinks whenever an app is maximized.',
    color: 'text-fuchsia-400 bg-fuchsia-500/15',
  },
  {
    icon: Camera,
    title: 'Live Camera Search (Android)',
    desc: 'Ask "What is this?" or "Read this label" and Notch switches on your camera, streams a frame to Gemini Live, and explains it aloud.',
    color: 'text-cyan-400 bg-cyan-500/15',
  },
  {
    icon: CalendarClock,
    title: 'Direct & Scheduled Calls',
    desc: 'Tell your AI to call someone right now or schedule a call at an exact time ("Call Mom at 5:30 PM" or "in 15 minutes").',
    color: 'text-emerald-400 bg-emerald-500/15',
  },
  {
    icon: PhoneCall,
    title: 'PC-to-Phone Calling',
    desc: 'Link Windows Notch with Android Notch over Wi-Fi so you can tell your PC to call anyone and your phone places the call automatically.',
    color: 'text-blue-400 bg-blue-500/15',
  },
  {
    icon: Music2,
    title: 'Synced Lyrics & Media',
    desc: 'Artwork-tinted frosted glass with live karaoke lyrics, YouTube search, equalizer bars, and instant media controls.',
    color: 'text-amber-400 bg-amber-500/15',
  },
  {
    icon: Hand,
    title: 'Gestures, Claps & Smart Shelf',
    desc: 'Lock with a fist or double clap, drop screenshots onto the shelf, track to-dos, and stay healthy with automatic focus breaks.',
    color: 'text-violet-400 bg-violet-500/15',
  },
];

export default function App() {
  const [detected] = useState<PlatformId>(() => detectPlatform());
  const [releases, setReleases] = useState<Record<PlatformId, PlatformRelease>>(DEFAULT_RELEASES);
  const [menuOpen, setMenuOpen] = useState(false);

  useEffect(() => {
    fetchLatestReleases().then(setReleases);
  }, []);

  const primary = releases[detected];

  return (
    <div className="min-h-screen bg-[#090b12] text-slate-100">
      {/* Sticky Adaptive Navigation */}
      <header className="sticky top-0 z-40 border-b border-white/10 bg-[#090b12]/80 backdrop-blur-xl">
        <div className="mx-auto flex h-16 max-w-6xl items-center justify-between px-4 sm:px-6 lg:px-8">
          <a href="#" className="flex items-center gap-2.5">
            <img
              src="./logo.png"
              alt="Notch logo"
              className="h-8 w-8 rounded-xl border border-white/15 object-cover shadow"
            />
            <span className="font-display text-lg font-bold tracking-tight text-white">Notch</span>
          </a>

          <nav className="hidden items-center gap-7 text-sm font-medium text-slate-300 md:flex">
            <a href="#features" className="transition hover:text-white">
              Features
            </a>
            <a href="#live-camera" className="transition hover:text-white">
              Live Camera Demo
            </a>
            <a href="#cross-device" className="transition hover:text-white">
              PC ↔ Phone
            </a>
            <a href="#gallery" className="transition hover:text-white">
              Gallery
            </a>
            <a href="#download" className="transition hover:text-white">
              Download
            </a>
          </nav>

          <div className="hidden items-center gap-2.5 md:flex">
            <a
              href="https://github.com/nzizajules123/windows-notch"
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex items-center gap-1.5 rounded-full border border-white/10 bg-white/5 px-3.5 py-2 text-xs font-semibold text-slate-200 transition hover:bg-white/10"
            >
              <Github className="h-4 w-4" /> GitHub
            </a>
            <a
              href={primary.downloadUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex items-center gap-1.5 rounded-full bg-gradient-to-r from-cyan-400 via-violet-500 to-fuchsia-500 px-4 py-2 text-xs font-bold text-white shadow-lg shadow-fuchsia-500/20 transition hover:brightness-110"
            >
              <Download className="h-3.5 w-3.5" />
              {primary.name} {primary.version}
            </a>
          </div>

          <button
            type="button"
            onClick={() => setMenuOpen((o) => !o)}
            aria-label="Toggle menu"
            className="flex h-10 w-10 items-center justify-center rounded-xl border border-white/10 bg-white/5 text-white md:hidden"
          >
            {menuOpen ? <X className="h-5 w-5" /> : <Menu className="h-5 w-5" />}
          </button>
        </div>

        {/* Mobile adaptive drawer */}
        {menuOpen && (
          <div className="border-t border-white/10 bg-[#0d101a] px-4 py-4 md:hidden">
            <div className="flex flex-col gap-3 text-sm font-medium text-slate-200">
              <a href="#features" onClick={() => setMenuOpen(false)} className="py-1">
                Features
              </a>
              <a href="#live-camera" onClick={() => setMenuOpen(false)} className="py-1">
                Live Camera Demo
              </a>
              <a href="#cross-device" onClick={() => setMenuOpen(false)} className="py-1">
                PC ↔ Phone Calling
              </a>
              <a href="#gallery" onClick={() => setMenuOpen(false)} className="py-1">
                Gallery
              </a>
              <a href="#download" onClick={() => setMenuOpen(false)} className="py-1">
                All Downloads
              </a>
              <a
                href={primary.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="mt-2 flex items-center justify-center gap-2 rounded-2xl bg-gradient-to-r from-cyan-400 via-violet-500 to-fuchsia-500 py-3 text-sm font-bold text-white"
              >
                <Download className="h-4 w-4" />
                Download for {primary.name} ({primary.version})
              </a>
            </div>
          </div>
        )}
      </header>

      {/* Hero Section */}
      <section className="relative overflow-hidden pt-12 pb-20 sm:pt-20 sm:pb-28">
        <div className="pointer-events-none absolute -top-32 left-1/4 h-96 w-96 rounded-full bg-fuchsia-600/20 blur-3xl" />
        <div className="pointer-events-none absolute top-10 right-1/4 h-96 w-96 rounded-full bg-cyan-500/15 blur-3xl" />

        <div className="relative mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto max-w-3xl text-center">
            <div className="inline-flex items-center gap-2 rounded-full border border-white/10 bg-white/5 px-3.5 py-1.5 text-xs font-medium text-cyan-300 backdrop-blur">
              <Sparkles className="h-3.5 w-3.5" />
              Windows {releases.windows.version} · Android {releases.android.version} · Open Source
            </div>

            <h1 className="mt-6 text-4xl font-extrabold tracking-tight text-white sm:text-6xl">
              The AI Dynamic Island that{' '}
              <span className="bg-gradient-to-r from-cyan-300 via-violet-400 to-fuchsia-400 bg-clip-text text-transparent">
                sees, talks, and calls
              </span>
            </h1>

            <p className="mx-auto mt-5 max-w-2xl text-base leading-relaxed text-slate-300 sm:text-lg">
              A living island at the top of your Windows, Android, Linux, and iOS screen. Talk to a pure
              Liquid-Aurora voice orb, point your phone camera to ask <em>&ldquo;What is this?&rdquo;</em>,
              schedule calls, and dial through your Android phone straight from your PC.
            </p>

            {/* Adaptive Primary + Multi-Platform Quick Download Buttons */}
            <div className="mt-8 flex flex-wrap items-center justify-center gap-3">
              <a
                href={primary.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex items-center gap-2.5 rounded-2xl bg-gradient-to-r from-cyan-400 via-violet-500 to-fuchsia-500 px-6 py-3.5 text-sm font-bold text-white shadow-xl shadow-fuchsia-500/25 transition hover:brightness-110 active:scale-[0.98]"
              >
                <Download className="h-4 w-4" />
                Download for {primary.name} ({primary.version})
              </a>
              <a
                href="#live-camera"
                className="inline-flex items-center gap-2 rounded-2xl border border-white/15 bg-white/5 px-5 py-3.5 text-sm font-semibold text-white transition hover:bg-white/10"
              >
                <Camera className="h-4 w-4 text-cyan-300" />
                Try Live Camera Demo
              </a>
            </div>

            {/* Direct platform pills so anyone can grab Windows, Android, Linux, or iOS in 1 click */}
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 text-xs">
              <a
                href={releases.windows.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-full border border-white/10 bg-white/[0.04] px-3 py-1.5 text-slate-300 transition hover:border-blue-400/40 hover:text-white"
              >
                <Laptop className="h-3.5 w-3.5 text-blue-400" /> Windows {releases.windows.version}
              </a>
              <a
                href={releases.android.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-full border border-white/10 bg-white/[0.04] px-3 py-1.5 text-slate-300 transition hover:border-emerald-400/40 hover:text-white"
              >
                <Smartphone className="h-3.5 w-3.5 text-emerald-400" /> Android {releases.android.version}
              </a>
              <a
                href={releases.linux.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-full border border-white/10 bg-white/[0.04] px-3 py-1.5 text-slate-300 transition hover:border-amber-400/40 hover:text-white"
              >
                <Terminal className="h-3.5 w-3.5 text-amber-400" /> Linux {releases.linux.version}
              </a>
              <a
                href={releases.ios.downloadUrl}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex items-center gap-1.5 rounded-full border border-white/10 bg-white/[0.04] px-3 py-1.5 text-slate-300 transition hover:border-fuchsia-400/40 hover:text-white"
              >
                <Apple className="h-3.5 w-3.5 text-fuchsia-400" /> iOS .ipa
              </a>
            </div>
          </div>

          {/* Interactive Hero Notch & Aurora Orb Preview */}
          <div className="mt-12 sm:mt-16">
            <HeroNotchStage />
          </div>
        </div>
      </section>

      {/* Feature Bento Grid */}
      <section id="features" className="border-t border-white/10 py-20 sm:py-28">
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="max-w-2xl">
            <p className="text-xs font-bold tracking-[0.2em] text-fuchsia-400 uppercase">
              Everything It Does
            </p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
              Built to stay out of your way until you need it
            </h2>
          </div>

          <div className="mt-12 grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {FEATURES.map((f) => {
              const Icon = f.icon;
              return (
                <div
                  key={f.title}
                  className="rounded-3xl border border-white/10 bg-white/[0.03] p-6 transition hover:border-white/20 hover:bg-white/[0.05]"
                >
                  <div className={`inline-flex h-11 w-11 items-center justify-center rounded-2xl ${f.color}`}>
                    <Icon className="h-5 w-5" />
                  </div>
                  <h3 className="mt-4 text-lg font-bold text-white">{f.title}</h3>
                  <p className="mt-2 text-sm leading-relaxed text-slate-400">{f.desc}</p>
                </div>
              );
            })}
          </div>
        </div>
      </section>

      {/* Interactive Android Live Camera Search Demo */}
      <LiveCameraDemo />

      {/* Interactive Windows ↔ Android Calling & Scheduled Calls */}
      <CrossDeviceDemo />

      {/* Real Screenshots Gallery */}
      <ScreenshotsGallery />

      {/* Adaptive Multi-Platform Download Hub */}
      <DownloadSection detected={detected} releases={releases} />

      {/* Privacy & Footer */}
      <footer className="border-t border-white/10 bg-[#07090f] py-12">
        <div className="mx-auto flex max-w-6xl flex-col items-center justify-between gap-6 px-4 text-center sm:flex-row sm:px-6 sm:text-left lg:px-8">
          <div className="flex items-center gap-3">
            <img src="./logo.png" alt="Notch" className="h-9 w-9 rounded-xl border border-white/10" />
            <div>
              <p className="font-display text-sm font-bold text-white">Notch Island</p>
              <p className="flex items-center justify-center gap-1.5 text-xs text-slate-400 sm:justify-start">
                <ShieldCheck className="h-3.5 w-3.5 text-emerald-400" />
                Free, open-source &amp; local-first. Your keys stay encrypted on your device.
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center justify-center gap-5 text-xs font-medium text-slate-400">
            <a
              href="https://github.com/nzizajules123/windows-notch"
              target="_blank"
              rel="noopener noreferrer"
              className="hover:text-white"
            >
              Source Code
            </a>
            <a
              href="https://github.com/nzizajules123/windows-notch/releases"
              target="_blank"
              rel="noopener noreferrer"
              className="hover:text-white"
            >
              All Releases
            </a>
            <a href="#live-camera" className="hover:text-white">
              Live Camera Demo
            </a>
            <a href="#download" className="hover:text-white">
              Download
            </a>
          </div>
        </div>
      </footer>
    </div>
  );
}
