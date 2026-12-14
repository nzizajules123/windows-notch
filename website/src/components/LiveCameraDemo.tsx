import { useEffect, useRef, useState } from 'react';
import { Camera, CheckCircle2, Eye, Mic, Sparkles, Video, VideoOff, Volume2, VolumeX } from 'lucide-react';
import { AuroraOrb, OrbMode } from './AuroraOrb';

interface DemoScene {
  id: string;
  label: string;
  prompt: string;
  badge: string;
  accentFrom: string;
  accentTo: string;
  emoji: string;
  visualTitle: string;
  visualSub: string;
  aiAnswer: string;
}

const SCENES: DemoScene[] = [
  {
    id: 'espresso',
    label: 'Espresso Maker',
    prompt: 'What is this?',
    badge: 'Kitchen Appliance',
    accentFrom: '#92400e',
    accentTo: '#1c1917',
    emoji: '☕',
    visualTitle: 'Stovetop Moka Pot',
    visualSub: 'Aluminum 6-cup espresso brewer',
    aiAnswer:
      'That is a stovetop Moka pot espresso maker. Fill the bottom chamber with hot water up to the safety valve, add finely ground coffee to the basket, and heat on medium-low until it brews into the top pot.',
  },
  {
    id: 'plant',
    label: 'Houseplant',
    prompt: 'What plant is this and how do I care for it?',
    badge: 'Botany ID',
    accentFrom: '#065f46',
    accentTo: '#0f172a',
    emoji: '🪴',
    visualTitle: 'Monstera Deliciosa',
    visualSub: 'Split-leaf tropical houseplant',
    aiAnswer:
      'This is a Monstera deliciosa, also called the Swiss Cheese Plant. Keep it in bright indirect sunlight and water about once a week when the top two inches of soil feel dry.',
  },
  {
    id: 'board',
    label: 'Circuit Board',
    prompt: 'Look at this — what board is it?',
    badge: 'Hardware',
    accentFrom: '#1e3a8a',
    accentTo: '#090d16',
    emoji: '🔌',
    visualTitle: 'Raspberry Pi 5',
    visualSub: 'Single-board computer · 40-pin GPIO',
    aiAnswer:
      'That is a Raspberry Pi single-board computer. I can see the 40-pin GPIO header along the top edge, dual micro-HDMI ports, and USB 3.0 ports — great for home servers or robotics projects.',
  },
  {
    id: 'label',
    label: 'Medicine Label',
    prompt: 'Read this label for me',
    badge: 'Text & Label Reader',
    accentFrom: '#701a75',
    accentTo: '#0f172a',
    emoji: '💊',
    visualTitle: 'Vitamin D3 · 1000 IU',
    visualSub: 'Take 1 softgel daily with a meal',
    aiAnswer:
      'The bottle says Vitamin D3, 1,000 IU. The directions recommend taking one softgel daily with a meal, and storing it in a cool, dry place away from direct sunlight.',
  },
];

type DemoStage = 'idle' | 'listening' | 'capturing' | 'analyzing' | 'speaking';

export function LiveCameraDemo() {
  const [sceneId, setSceneId] = useState<string>(SCENES[0].id);
  const [stage, setStage] = useState<DemoStage>('idle');
  const [speakOutLoud, setSpeakOutLoud] = useState(false);
  const [useRealCamera, setUseRealCamera] = useState(false);
  const [camError, setCamError] = useState<string | null>(null);
  const [capturedSnap, setCapturedSnap] = useState<string | null>(null);

  const videoRef = useRef<HTMLVideoElement | null>(null);
  const streamRef = useRef<MediaStream | null>(null);
  const timersRef = useRef<number[]>([]);

  const scene = SCENES.find((s) => s.id === sceneId) ?? SCENES[0];

  const clearTimers = () => {
    timersRef.current.forEach((id) => window.clearTimeout(id));
    timersRef.current = [];
  };

  const stopWebcam = () => {
    streamRef.current?.getTracks().forEach((t) => t.stop());
    streamRef.current = null;
    if (videoRef.current) videoRef.current.srcObject = null;
  };

  useEffect(() => {
    return () => {
      clearTimers();
      stopWebcam();
      if ('speechSynthesis' in window) window.speechSynthesis.cancel();
    };
  }, []);

  const toggleRealCamera = async () => {
    setCamError(null);
    setCapturedSnap(null);
    if (useRealCamera) {
      stopWebcam();
      setUseRealCamera(false);
      setStage('idle');
      return;
    }
    if (!navigator.mediaDevices?.getUserMedia) {
      setCamError('Camera access is not available in this browser.');
      return;
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: { ideal: 'environment' }, width: { ideal: 640 }, height: { ideal: 480 } },
        audio: false,
      });
      streamRef.current = stream;
      setUseRealCamera(true);
      requestAnimationFrame(() => {
        if (videoRef.current) {
          videoRef.current.srcObject = stream;
          videoRef.current.play().catch(() => {});
        }
      });
    } catch {
      setCamError('Camera permission was declined — you can still try all interactive presets below.');
    }
  };

  const runLiveSearch = () => {
    clearTimers();
    setCapturedSnap(null);
    if ('speechSynthesis' in window) window.speechSynthesis.cancel();

    setStage('listening');

    const t1 = window.setTimeout(() => {
      setStage('capturing');
      if (useRealCamera && videoRef.current && videoRef.current.videoWidth > 0) {
        const c = document.createElement('canvas');
        c.width = videoRef.current.videoWidth;
        c.height = videoRef.current.videoHeight;
        const g = c.getContext('2d');
        if (g) {
          g.drawImage(videoRef.current, 0, 0);
          setCapturedSnap(c.toDataURL('image/jpeg', 0.8));
        }
      }
    }, 950);

    const t2 = window.setTimeout(() => {
      setStage('analyzing');
    }, 1850);

    const t3 = window.setTimeout(() => {
      setStage('speaking');
      if (speakOutLoud && 'speechSynthesis' in window) {
        const text = useRealCamera
          ? 'Camera frame captured! On Android Notch Island, this upright JPEG frame streams directly to Gemini Live so it identifies whatever you hold up and explains it aloud.'
          : scene.aiAnswer;
        const u = new SpeechSynthesisUtterance(text);
        u.rate = 1.04;
        window.speechSynthesis.speak(u);
      }
    }, 2850);

    timersRef.current = [t1, t2, t3];
  };

  const orbMode: OrbMode =
    stage === 'speaking'
      ? 'speaking'
      : stage === 'listening'
        ? 'listening'
        : stage === 'capturing' || stage === 'analyzing'
          ? 'connecting'
          : 'idle';

  const activeStep =
    stage === 'listening'
      ? 1
      : stage === 'capturing'
        ? 2
        : stage === 'analyzing' || stage === 'speaking'
          ? 3
          : 0;

  return (
    <section id="live-camera" className="relative py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-2xl">
          <p className="text-xs font-bold tracking-[0.2em] text-cyan-400 uppercase">
            Android 1.14 · Live Visual AI
          </p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
            Ask &ldquo;What is this?&rdquo; — your Notch opens the camera and explains it live
          </h2>
          <p className="mt-4 text-base text-slate-400 sm:text-lg">
            Try the interactive demo below. Pick an object (or switch on your own camera), tap{' '}
            <span className="font-semibold text-white">Ask: What is this?</span>, and watch how the Android
            Notch hides the dark pill, floats the pure Aurora Orb, snaps a frame with <code className="rounded bg-white/10 px-1.5 py-0.5 text-xs text-cyan-300">CameraEye</code>, and explains what it sees.
          </p>
        </div>

        <div className="mt-12 grid grid-cols-1 items-center gap-10 lg:grid-cols-12">
          {/* Left: Interactive Android Phone Mockup */}
          <div className="flex justify-center lg:col-span-5">
            <div className="relative w-full max-w-[310px] rounded-[46px] border-[6px] border-slate-800 bg-[#07090f] p-3 shadow-2xl shadow-cyan-500/10">
              {/* Phone Screen */}
              <div className="relative flex h-[560px] flex-col justify-between overflow-hidden rounded-[36px] bg-slate-950">
                {/* Camera viewfinder or simulated real-world scene */}
                {useRealCamera ? (
                  <div className="absolute inset-0 bg-black">
                    <video
                      ref={videoRef}
                      playsInline
                      muted
                      className="h-full w-full object-cover"
                    />
                    {capturedSnap && stage !== 'idle' && (
                      <img
                        src={capturedSnap}
                        alt="Captured frame"
                        className="absolute inset-0 h-full w-full object-cover opacity-95"
                      />
                    )}
                  </div>
                ) : (
                  <div
                    className="absolute inset-0 flex flex-col items-center justify-center p-6 text-center transition-all duration-500"
                    style={{
                      background: `radial-gradient(circle at 50% 42%, ${scene.accentFrom}, ${scene.accentTo} 78%)`,
                    }}
                  >
                    <div className="text-7xl drop-shadow-2xl transition-transform duration-500">
                      {scene.emoji}
                    </div>
                    <p className="mt-4 text-lg font-bold text-white">{scene.visualTitle}</p>
                    <p className="mt-1 text-xs text-white/70">{scene.visualSub}</p>
                  </div>
                )}

                {/* Camera capture flash + scanning reticle overlay */}
                {(stage === 'capturing' || stage === 'analyzing') && (
                  <div className="pointer-events-none absolute inset-0 z-10 flex items-center justify-center">
                    <div className="relative h-52 w-52 rounded-3xl border-2 border-cyan-400/80 shadow-[0_0_40px_rgba(34,211,238,0.35)]">
                      <div className="animate-scanline absolute inset-x-0 top-0 h-1 bg-gradient-to-r from-transparent via-cyan-300 to-transparent" />
                      <span className="absolute -top-3 left-1/2 -translate-x-1/2 whitespace-nowrap rounded-full bg-cyan-500/90 px-2.5 py-0.5 text-[10px] font-bold tracking-wider text-slate-950 uppercase">
                        {stage === 'capturing' ? '📸 CameraEye Capture' : '✨ Streaming to Gemini'}
                      </span>
                    </div>
                  </div>
                )}

                {/* Top of phone screen: PURE floating Aurora Voice Orb (NO dark notch, NO caption box!) */}
                <div className="relative z-20 flex flex-col items-center pt-2">
                  <div className="flex w-full items-center justify-between px-5 text-[11px] font-semibold text-white/80">
                    <span>9:41</span>
                    <span>5G · 92%</span>
                  </div>
                  <div className="-mt-2">
                    <AuroraOrb
                      mode={orbMode}
                      size={74}
                      onClick={runLiveSearch}
                      title="Tap orb to run live camera search"
                    />
                  </div>
                </div>

                {/* Bottom overlay: user prompt & AI spoken reply readout (demo visualization) */}
                <div className="relative z-20 m-3 space-y-2 rounded-2xl border border-white/15 bg-slate-950/80 p-3.5 backdrop-blur-xl">
                  <div className="flex items-center justify-between text-[11px]">
                    <span className="inline-flex items-center gap-1.5 font-semibold text-cyan-300">
                      <Mic className="h-3.5 w-3.5" />
                      {stage === 'idle' && 'Tap below to ask'}
                      {stage === 'listening' && `You: "${scene.prompt}"`}
                      {stage === 'capturing' && 'Switching on rear camera…'}
                      {stage === 'analyzing' && 'Analyzing live frame…'}
                      {stage === 'speaking' && 'Notch AI speaking aloud'}
                    </span>
                    <span className="rounded-full bg-white/10 px-2 py-0.5 text-[10px] text-slate-300">
                      {useRealCamera ? 'Live Cam' : scene.badge}
                    </span>
                  </div>

                  {stage === 'speaking' ? (
                    <p className="text-xs leading-relaxed text-slate-100">
                      {useRealCamera
                        ? 'Frame captured! On Android Notch Island, this upright JPEG frame streams straight to Gemini Live so it identifies whatever you hold up and explains it aloud.'
                        : scene.aiAnswer}
                    </p>
                  ) : (
                    <p className="text-xs text-slate-400">
                      {stage === 'idle'
                        ? 'Notice the top of the phone: only the Aurora Orb floats — no dark notch pill and no caption box blocking your view.'
                        : 'Hands-free: camera opens for ~480ms, grabs a crisp frame, and closes immediately.'}
                    </p>
                  )}

                  <button
                    type="button"
                    onClick={runLiveSearch}
                    className="mt-1 flex w-full items-center justify-center gap-2 rounded-xl bg-gradient-to-r from-cyan-500 via-violet-500 to-fuchsia-500 py-2.5 text-xs font-bold text-white shadow-lg shadow-fuchsia-500/20 transition hover:brightness-110 active:scale-[0.98]"
                  >
                    <Camera className="h-3.5 w-3.5" />
                    Ask: &ldquo;{scene.prompt}&rdquo;
                  </button>
                </div>
              </div>
            </div>
          </div>

          {/* Right: Controls + Under-the-Hood Live Pipeline */}
          <div className="space-y-6 lg:col-span-7">
            {/* Object preset selector + Webcam toggle */}
            <div className="rounded-3xl border border-white/10 bg-white/[0.03] p-5 sm:p-6">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <h3 className="text-sm font-semibold text-white">1. Choose what the camera sees</h3>
                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    onClick={() => setSpeakOutLoud((s) => !s)}
                    className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1.5 text-xs font-medium transition ${
                      speakOutLoud
                        ? 'border-cyan-400/40 bg-cyan-500/15 text-cyan-200'
                        : 'border-white/10 bg-white/5 text-slate-300 hover:bg-white/10'
                    }`}
                  >
                    {speakOutLoud ? <Volume2 className="h-3.5 w-3.5" /> : <VolumeX className="h-3.5 w-3.5" />}
                    {speakOutLoud ? 'Voice On' : 'Voice Off'}
                  </button>
                  <button
                    type="button"
                    onClick={toggleRealCamera}
                    className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1.5 text-xs font-medium transition ${
                      useRealCamera
                        ? 'border-rose-400/40 bg-rose-500/15 text-rose-200'
                        : 'border-white/10 bg-white/5 text-slate-300 hover:bg-white/10'
                    }`}
                  >
                    {useRealCamera ? <VideoOff className="h-3.5 w-3.5" /> : <Video className="h-3.5 w-3.5" />}
                    {useRealCamera ? 'Stop Camera' : 'Use My Camera'}
                  </button>
                </div>
              </div>

              {camError && (
                <p className="mt-3 rounded-xl border border-amber-500/20 bg-amber-500/10 px-3 py-2 text-xs text-amber-200">
                  {camError}
                </p>
              )}

              <div className="mt-4 grid grid-cols-2 gap-2.5 sm:grid-cols-4">
                {SCENES.map((s) => {
                  const selected = !useRealCamera && sceneId === s.id;
                  return (
                    <button
                      key={s.id}
                      type="button"
                      onClick={() => {
                        if (useRealCamera) {
                          stopWebcam();
                          setUseRealCamera(false);
                        }
                        setSceneId(s.id);
                        setStage('idle');
                      }}
                      className={`flex flex-col items-center gap-1.5 rounded-2xl border p-3 text-center transition ${
                        selected
                          ? 'border-cyan-400/50 bg-cyan-500/15 text-white shadow-sm shadow-cyan-500/10'
                          : 'border-white/10 bg-white/[0.02] text-slate-300 hover:bg-white/[0.06]'
                      }`}
                    >
                      <span className="text-2xl">{s.emoji}</span>
                      <span className="text-xs font-medium">{s.label}</span>
                    </button>
                  );
                })}
              </div>
            </div>

            {/* 3-Step Live Architecture Timeline */}
            <div className="space-y-3">
              {[
                {
                  step: 1,
                  icon: Mic,
                  title: 'Voice triggers look_with_camera',
                  desc: 'Say "What is this?", "Read this label", or "Look with the front camera". Gemini Live invokes the camera tool automatically.',
                },
                {
                  step: 2,
                  icon: Camera,
                  title: 'CameraEye grabs an upright JPEG & closes lens',
                  desc: 'A translucent Camera2 capture warms up auto-exposure for ~480ms, corrects sensor rotation, compresses to ~50 KB, and releases the camera immediately.',
                },
                {
                  step: 3,
                  icon: Eye,
                  title: 'Gemini Live sees the frame & explains it aloud',
                  desc: 'The JPEG streams over realtimeInput.video while the Aurora Orb shifts into vibrant Speaking mode and answers naturally in your language.',
                },
              ].map((item) => {
                const Icon = item.icon;
                const isDone = activeStep > item.step || (stage === 'speaking' && item.step === 3);
                const isCurrent = activeStep === item.step && stage !== 'speaking';
                return (
                  <div
                    key={item.step}
                    className={`flex items-start gap-4 rounded-2xl border p-4 transition-all duration-300 ${
                      isCurrent
                        ? 'border-cyan-400/50 bg-cyan-500/10'
                        : isDone
                          ? 'border-emerald-400/30 bg-emerald-500/5'
                          : 'border-white/10 bg-white/[0.02]'
                    }`}
                  >
                    <div
                      className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${
                        isDone
                          ? 'bg-emerald-500/20 text-emerald-300'
                          : isCurrent
                            ? 'bg-cyan-500/20 text-cyan-300'
                            : 'bg-white/10 text-slate-400'
                      }`}
                    >
                      {isDone ? <CheckCircle2 className="h-4 w-4" /> : <Icon className="h-4 w-4" />}
                    </div>
                    <div>
                      <h4 className="flex items-center gap-2 text-sm font-semibold text-white">
                        {item.title}
                        {isCurrent && <Sparkles className="h-3.5 w-3.5 animate-pulse text-cyan-300" />}
                      </h4>
                      <p className="mt-1 text-xs leading-relaxed text-slate-400">{item.desc}</p>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        </div>
      </div>
    </section>
  );
}
