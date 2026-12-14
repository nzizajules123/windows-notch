import { useEffect, useRef } from 'react';

export type OrbMode = 'idle' | 'connecting' | 'listening' | 'speaking';

interface AuroraOrbProps {
  mode: OrbMode;
  size?: number;
  onClick?: () => void;
  className?: string;
  title?: string;
}

function lerpColor(a: [number, number, number], b: [number, number, number], t: number): [number, number, number] {
  const c = Math.max(0, Math.min(1, t));
  return [
    Math.round(a[0] + (b[0] - a[0]) * c),
    Math.round(a[1] + (b[1] - a[1]) * c),
    Math.round(a[2] + (b[2] - a[2]) * c),
  ];
}

function rgba(c: [number, number, number], a: number): string {
  return `rgba(${c[0]}, ${c[1]}, ${c[2]}, ${Math.max(0, Math.min(1, a))})`;
}

/**
 * HTML5 Canvas port of the Windows 1.30 / Android 1.14 Liquid-Aurora Voice Orb:
 * rotating multi-stop aurora mesh gradient, 4 swirling plasma clouds, dual-layer
 * voice-reactive wave ribbons, luminous pulsing core, and rotating Fresnel glass rim.
 */
export function AuroraOrb({ mode, size = 112, onClick, className = '', title }: AuroraOrbProps) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const modeRef = useRef<OrbMode>(mode);
  modeRef.current = mode;

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    canvas.width = Math.round(size * dpr);
    canvas.height = Math.round(size * dpr);

    let raf = 0;
    let last = performance.now();
    let phase = 0;
    let energy = 0.2;
    let energyVel = 0;
    let speakBlend = modeRef.current === 'speaking' ? 1 : 0;

    const draw = (now: number) => {
      const dt = Math.min(0.05, Math.max(0.001, (now - last) / 1000));
      last = now;
      const t = now / 1000;
      const m = modeRef.current;

      const target =
        m === 'speaking'
          ? 0.68 * (0.68 + 0.32 * Math.abs(Math.sin(t * 5.6 + Math.sin(t * 2.3) * 1.4)))
          : m === 'listening'
            ? 0.28 + 0.16 * Math.abs(Math.sin(t * 3.1))
            : m === 'connecting'
              ? 0.22 + 0.08 * Math.sin(t * 2.8)
              : 0.14 + 0.04 * Math.sin(t * 1.8);

      const acc = (target - energy) * 120 - energyVel * 11;
      energyVel += acc * dt;
      energy = Math.max(0, Math.min(1.25, energy + energyVel * dt));

      const blendK = 1 - Math.pow(0.003, dt);
      speakBlend += ((m === 'speaking' ? 1 : 0) - speakBlend) * blendK;
      phase += dt * (1.25 + energy * 2.2);

      ctx.save();
      ctx.scale(dpr, dpr);
      ctx.clearRect(0, 0, size, size);

      const cx = size / 2;
      const cy = size / 2;
      const e = energy;
      const sb = speakBlend;
      const baseR = size * (0.31 + e * 0.04);
      const wobble = baseR * (0.018 + sb * 0.02 + e * 0.036);

      const cBase1 = lerpColor([22, 59, 143], [59, 29, 143], sb);
      const cBase2 = lerpColor([2, 132, 199], [168, 36, 184], sb);
      const cBase3 = lerpColor([13, 148, 136], [236, 72, 153], sb);
      const cBase4 = lerpColor([79, 70, 229], [6, 214, 242], sb);

      const cPrimary = lerpColor([56, 189, 248], [0, 245, 255], sb);
      const cSecondary = lerpColor([129, 140, 248], [255, 60, 172], sb);
      const cTertiary = lerpColor([45, 212, 191], [139, 92, 246], sb);
      const cAccent = lerpColor([165, 243, 252], [255, 190, 92], sb);

      // 1. Soft atmospheric outer halo
      const auraR = Math.min(cx - 1, baseR * (1.44 + e * 0.14));
      const aura = ctx.createRadialGradient(cx, cy, 0, cx, cy, auraR);
      aura.addColorStop(0, rgba(cPrimary, 0.36 + e * 0.18));
      aura.addColorStop(0.5, rgba(cSecondary, 0.22 + e * 0.12));
      aura.addColorStop(0.8, rgba(cTertiary, 0.08 + e * 0.06));
      aura.addColorStop(1, 'rgba(0,0,0,0)');
      ctx.fillStyle = aura;
      ctx.beginPath();
      ctx.arc(cx, cy, auraR, 0, Math.PI * 2);
      ctx.fill();

      // 2. Organic liquid contour
      const buildContour = () => {
        ctx.beginPath();
        const steps = 64;
        for (let i = 0; i <= steps; i++) {
          const a = (i / steps) * Math.PI * 2;
          const m2 = Math.sin(a * 2 + phase * 1.55) * 0.34;
          const m3 = Math.cos(a * 3 - phase * 2.05) * 0.32;
          const m4 = Math.sin(a * 4 + phase * 2.85) * 0.2;
          const m5 = Math.cos(a * 5 - phase * 3.35) * 0.14;
          const r = baseR + wobble * (m2 + m3 + m4 + m5);
          const x = cx + Math.cos(a) * r;
          const y = cy + Math.sin(a) * r;
          if (i === 0) ctx.moveTo(x, y);
          else ctx.lineTo(x, y);
        }
        ctx.closePath();
      };

      ctx.save();
      buildContour();
      ctx.clip();

      // 3. Rotating aurora mesh-gradient base
      const ga = phase * 0.65;
      const gx = Math.cos(ga) * baseR * 1.15;
      const gy = Math.sin(ga) * baseR * 1.15;
      const baseGrad = ctx.createLinearGradient(cx - gx, cy - gy, cx + gx, cy + gy);
      baseGrad.addColorStop(0, rgba(cBase1, 0.96));
      baseGrad.addColorStop(0.36, rgba(cBase2, 0.94));
      baseGrad.addColorStop(0.7, rgba(cBase3, 0.94));
      baseGrad.addColorStop(1, rgba(cBase4, 0.96));
      ctx.fillStyle = baseGrad;
      ctx.fillRect(0, 0, size, size);

      // 4 swirling plasma clouds
      const orbitR = baseR * (0.34 + e * 0.16);
      const drawCloud = (px: number, py: number, r: number, col: [number, number, number], alpha: number) => {
        const g = ctx.createRadialGradient(px, py, 0, px, py, r);
        g.addColorStop(0, rgba(col, alpha));
        g.addColorStop(0.52, rgba(col, alpha * 0.36));
        g.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.fillStyle = g;
        ctx.beginPath();
        ctx.arc(px, py, r, 0, Math.PI * 2);
        ctx.fill();
      };

      drawCloud(cx + Math.cos(phase * 1.08) * orbitR, cy + Math.sin(phase * 1.28) * orbitR, baseR * (0.94 + e * 0.1), cPrimary, 0.78 + e * 0.12);
      drawCloud(cx + Math.cos(phase * 0.86 + 2.1) * orbitR, cy + Math.sin(phase * 1.14 + 2.1) * orbitR, baseR * (0.92 + e * 0.12), cSecondary, 0.74 + sb * 0.14);
      drawCloud(cx + Math.cos(-phase * 1.16 + 4.2) * orbitR * 0.92, cy + Math.sin(-phase * 0.94 + 4.2) * orbitR * 0.92, baseR * 0.86, cTertiary, 0.68);
      drawCloud(cx + Math.cos(phase * 1.42 + 5.2) * orbitR * 0.78, cy + Math.sin(-phase * 1.32 + 5.2) * orbitR * 0.78, baseR * (0.68 + e * 0.16), cAccent, 0.42 + sb * 0.28 + e * 0.14);

      // Subtle 3D inner depth shading
      const depth = ctx.createRadialGradient(cx - baseR * 0.08, cy - baseR * 0.12, 0, cx, cy, baseR * 1.15);
      depth.addColorStop(0, 'rgba(0,0,0,0)');
      depth.addColorStop(0.64, 'rgba(0,0,0,0)');
      depth.addColorStop(1, 'rgba(11,10,38,0.34)');
      ctx.fillStyle = depth;
      ctx.fillRect(0, 0, size, size);

      // Voice-reactive dual-layer plasma wave ribbons
      for (let wIdx = 0; wIdx < 2; wIdx++) {
        const freq = wIdx === 0 ? 2.8 : 4.4;
        const amp = baseR * (0.12 + e * 0.24) * (wIdx === 0 ? 1 : 0.74);
        const wPhase = phase * (wIdx === 0 ? 2.7 : -3.2) + wIdx * 1.5;

        const traceWave = () => {
          ctx.beginPath();
          for (let j = 0; j <= 36; j++) {
            const u = (j / 36) * 2 - 1;
            const env = Math.max(0, 1 - u * u);
            const x = cx + u * baseR * 0.9;
            const y = cy + Math.sin(u * freq * Math.PI + wPhase) * amp * env;
            if (j === 0) ctx.moveTo(x, y);
            else ctx.lineTo(x, y);
          }
        };

        const gGlow = ctx.createLinearGradient(cx - baseR, cy, cx + baseR, cy);
        gGlow.addColorStop(0, 'rgba(0,0,0,0)');
        gGlow.addColorStop(0.3, rgba(wIdx === 0 ? cPrimary : cSecondary, 0.36 + e * 0.22));
        gGlow.addColorStop(0.5, rgba([255, 255, 255], 0.48 + e * 0.18));
        gGlow.addColorStop(0.7, rgba(wIdx === 0 ? cAccent : cTertiary, 0.34 + e * 0.18));
        gGlow.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.strokeStyle = gGlow;
        ctx.lineWidth = 3.8 + e * 2;
        ctx.lineCap = 'round';
        traceWave();
        ctx.stroke();

        const gCore = ctx.createLinearGradient(cx - baseR, cy, cx + baseR, cy);
        gCore.addColorStop(0, 'rgba(0,0,0,0)');
        gCore.addColorStop(0.28, rgba(wIdx === 0 ? cPrimary : cAccent, 0.74 + e * 0.2));
        gCore.addColorStop(0.5, 'rgba(255,255,255,0.92)');
        gCore.addColorStop(0.72, rgba(wIdx === 0 ? cSecondary : cPrimary, 0.68));
        gCore.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.strokeStyle = gCore;
        ctx.lineWidth = 1.4 + e * 0.5;
        traceWave();
        ctx.stroke();
      }

      // Luminous pulsing heart
      const coreR = baseR * (0.24 + e * 0.15) * 1.6;
      const heart = ctx.createRadialGradient(cx, cy, 0, cx, cy, coreR);
      heart.addColorStop(0, `rgba(255,255,255,${0.78 + e * 0.16})`);
      heart.addColorStop(0.42, rgba(lerpColor(cPrimary, cAccent, sb * 0.5), 0.42));
      heart.addColorStop(1, 'rgba(0,0,0,0)');
      ctx.fillStyle = heart;
      ctx.beginPath();
      ctx.arc(cx, cy, coreR, 0, Math.PI * 2);
      ctx.fill();

      // Top-left glossy glass specular highlight + pinpoint glint
      ctx.save();
      ctx.translate(cx - baseR * 0.18, cy - baseR * 0.48);
      ctx.rotate(-0.38);
      const spec = ctx.createLinearGradient(0, -baseR * 0.24, 0, baseR * 0.24);
      spec.addColorStop(0, 'rgba(255,255,255,0.82)');
      spec.addColorStop(0.5, 'rgba(255,255,255,0.2)');
      spec.addColorStop(1, 'rgba(255,255,255,0)');
      ctx.fillStyle = spec;
      ctx.beginPath();
      ctx.ellipse(0, 0, baseR * 0.38, baseR * 0.2, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();

      ctx.fillStyle = 'rgba(255,255,255,0.95)';
      ctx.beginPath();
      ctx.arc(cx - baseR * 0.34, cy - baseR * 0.42, baseR * 0.08, 0, Math.PI * 2);
      ctx.fill();

      ctx.restore(); // end clip

      // 4. Rotating iridescent Fresnel glass rim
      const ra = phase * 0.5;
      const rx = Math.cos(ra) * baseR;
      const ry = Math.sin(ra) * baseR;
      const rim = ctx.createLinearGradient(cx - rx, cy - ry, cx + rx, cy + ry);
      rim.addColorStop(0, 'rgba(255,255,255,0.88)');
      rim.addColorStop(0.28, rgba(cPrimary, 0.72));
      rim.addColorStop(0.56, rgba(cSecondary, 0.68));
      rim.addColorStop(0.8, rgba(cAccent, 0.62));
      rim.addColorStop(1, 'rgba(255,255,255,0.48)');
      ctx.strokeStyle = rim;
      ctx.lineWidth = 1.6;
      buildContour();
      ctx.stroke();

      ctx.restore();
      raf = requestAnimationFrame(draw);
    };

    raf = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(raf);
  }, [size]);

  return (
    <canvas
      ref={canvasRef}
      style={{ width: size, height: size }}
      onClick={onClick}
      title={title}
      className={`select-none ${onClick ? 'cursor-pointer transition-transform active:scale-95' : ''} ${className}`}
    />
  );
}
