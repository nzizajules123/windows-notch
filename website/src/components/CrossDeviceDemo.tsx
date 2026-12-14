import { useState } from 'react';
import { ArrowRight, CalendarClock, Laptop, PhoneCall, Smartphone, Wifi } from 'lucide-react';

interface CallPreset {
  id: string;
  voice: string;
  tool: string;
  phoneResult: string;
  badge: string;
}

const PRESETS: CallPreset[] = [
  {
    id: 'call-now',
    voice: '"Hey Notch, call Mom"',
    tool: 'call_on_phone → PhoneLink ("call_phone")',
    phoneResult: 'Android Notch resolves "Mom" from contacts & dials immediately 📞',
    badge: 'Instant Call',
  },
  {
    id: 'schedule-time',
    voice: '"Call John at 5:30 PM"',
    tool: 'schedule_phone_call → PhoneLink ("schedule_call")',
    phoneResult: 'Scheduled call to John at 17:30 — Android places it automatically ⏰',
    badge: 'Scheduled Time',
  },
  {
    id: 'schedule-mins',
    voice: '"Call Mama in 15 minutes"',
    tool: 'schedule_phone_call → in_minutes: 15',
    phoneResult: 'Countdown set on Android — calls Mama automatically in 15 min ✅',
    badge: 'Countdown Call',
  },
  {
    id: 'find-phone',
    voice: '"Where is my phone?"',
    tool: 'ring_phone → PhoneLink ("ring")',
    phoneResult: 'Rings your Android phone at max alarm volume (even on silent) 🔊',
    badge: 'Find My Phone',
  },
];

export function CrossDeviceDemo() {
  const [selected, setSelected] = useState<CallPreset>(PRESETS[0]);

  return (
    <section id="cross-device" className="border-y border-white/10 bg-white/[0.02] py-20 sm:py-28">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="max-w-2xl">
          <p className="text-xs font-bold tracking-[0.2em] text-fuchsia-400 uppercase">
            Windows ↔ Android PhoneLink
          </p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
            Tell your PC to call someone — your Android phone dials automatically
          </h2>
          <p className="mt-4 text-base text-slate-400 sm:text-lg">
            Pair once with a 6-digit code over your local Wi-Fi. No cloud middleman: your Windows Notch
            and Android Notch stay linked so you can call contacts, schedule calls, reply to chats, and
            share files hands-free.
          </p>
        </div>

        {/* Interactive voice command pills */}
        <div className="mt-8 flex flex-wrap gap-2.5">
          {PRESETS.map((p) => {
            const active = selected.id === p.id;
            return (
              <button
                key={p.id}
                type="button"
                onClick={() => setSelected(p)}
                className={`rounded-full border px-4 py-2 text-xs font-semibold transition sm:text-sm ${
                  active
                    ? 'border-fuchsia-400/50 bg-fuchsia-500/20 text-white shadow-md shadow-fuchsia-500/15'
                    : 'border-white/10 bg-white/5 text-slate-300 hover:bg-white/10'
                }`}
              >
                {p.voice}
              </button>
            );
          })}
        </div>

        {/* Visual 3-node bridge */}
        <div className="mt-8 grid grid-cols-1 items-stretch gap-4 md:grid-cols-3">
          {/* Windows Node */}
          <div className="flex flex-col justify-between rounded-3xl border border-white/10 bg-[#0f1320] p-6">
            <div>
              <div className="inline-flex items-center gap-2 rounded-full bg-blue-500/15 px-3 py-1 text-xs font-semibold text-blue-300">
                <Laptop className="h-3.5 w-3.5" /> Windows Notch
              </div>
              <p className="mt-4 text-lg font-bold text-white">{selected.voice}</p>
              <p className="mt-2 text-xs text-slate-400">
                You speak to your PC while working — Windows Notch looks up any saved nickname and
                forwards the request.
              </p>
            </div>
            <div className="mt-5 rounded-xl border border-white/10 bg-black/30 px-3 py-2 font-mono text-[11px] text-cyan-300">
              {selected.tool}
            </div>
          </div>

          {/* Local Encrypted Wi-Fi Bridge */}
          <div className="flex flex-col items-center justify-center rounded-3xl border border-fuchsia-500/20 bg-gradient-to-b from-fuchsia-500/10 via-violet-500/10 to-cyan-500/10 p-6 text-center">
            <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-white/10 text-cyan-300">
              <Wifi className="h-6 w-6" />
            </div>
            <p className="mt-3 text-sm font-bold text-white">Encrypted Local Wi-Fi Link</p>
            <p className="mt-1 text-xs text-slate-300">
              Paired with a 6-digit code &amp; secret token. Instant LAN latency (&lt;15ms).
            </p>
            <div className="mt-4 inline-flex items-center gap-2 rounded-full border border-white/15 bg-black/30 px-3 py-1 text-[11px] font-semibold text-fuchsia-200">
              <span>PC</span>
              <ArrowRight className="h-3.5 w-3.5" />
              <span>{selected.badge}</span>
              <ArrowRight className="h-3.5 w-3.5" />
              <span>Phone</span>
            </div>
          </div>

          {/* Android Node */}
          <div className="flex flex-col justify-between rounded-3xl border border-white/10 bg-[#0f1320] p-6">
            <div>
              <div className="inline-flex items-center gap-2 rounded-full bg-emerald-500/15 px-3 py-1 text-xs font-semibold text-emerald-300">
                <Smartphone className="h-3.5 w-3.5" /> Android Notch Island
              </div>
              <p className="mt-4 text-base font-bold text-white">{selected.phoneResult}</p>
              <p className="mt-2 text-xs text-slate-400">
                Uses Android Contacts + <code className="text-slate-300">CALL_PHONE</code> for
                hands-free dialing, or schedules via <code className="text-slate-300">ScheduledCalls</code>.
              </p>
            </div>
            <div className="mt-5 flex items-center gap-3 text-xs font-medium text-emerald-300">
              <span className="inline-flex items-center gap-1">
                <PhoneCall className="h-3.5 w-3.5" /> Direct Dial
              </span>
              <span className="text-white/20">•</span>
              <span className="inline-flex items-center gap-1">
                <CalendarClock className="h-3.5 w-3.5" /> Auto-Schedule
              </span>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
}
