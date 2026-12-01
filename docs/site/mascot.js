// Jango, the website's 3D guide: a glossy head in the notch's style — big eyes that follow you, a mouth that talks,
// a glowing antenna, music headphones. Built from 3D shapes in code (Three.js), so there's nothing heavy to download.
import * as THREE from "three";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";

export function createMascot(canvas) {
  const renderer = new THREE.WebGLRenderer({ canvas, alpha: true, antialias: true, powerPreference: "low-power" });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.05;

  const scene = new THREE.Scene();
  const pmrem = new THREE.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;

  const camera = new THREE.PerspectiveCamera(28, 1, 0.1, 50);
  camera.position.set(0, 0.15, 8.2);

  scene.add(new THREE.HemisphereLight(0xffffff, 0x302030, 0.6));
  const key = new THREE.DirectionalLight(0xffffff, 1.6);
  key.position.set(2.5, 3.5, 5);
  scene.add(key);
  const rim = new THREE.PointLight(0xff4f8f, 40, 12);
  rim.position.set(-3, 1.6, -2.2);
  scene.add(rim);
  const rim2 = new THREE.PointLight(0x7a6cff, 22, 12);
  rim2.position.set(3.2, -1.2, -2);
  scene.add(rim2);

  const root = new THREE.Group();   // floats
  const head = new THREE.Group();   // turns
  root.add(head);
  scene.add(root);

  // ---- materials
  const glass = new THREE.MeshPhysicalMaterial({ color: 0x14141b, roughness: 0.22, metalness: 0.2, clearcoat: 1, clearcoatRoughness: 0.08, sheen: 0.15, sheenColor: new THREE.Color(0xff5f99) });
  const white = new THREE.MeshPhysicalMaterial({ color: 0xffffff, roughness: 0.12, clearcoat: 1, clearcoatRoughness: 0.05 });
  const pupilMat = new THREE.MeshPhysicalMaterial({ color: 0x0c0c12, roughness: 0.2, clearcoat: 1 });
  const pink = new THREE.MeshPhysicalMaterial({ color: 0xff4f8f, roughness: 0.32, metalness: 0.1, clearcoat: 0.8, emissive: 0xff2f73, emissiveIntensity: 0.25 });
  const glow = new THREE.MeshStandardMaterial({ color: 0xff7aa8, emissive: 0xff3f86, emissiveIntensity: 1.6 });
  const mouthMat = new THREE.MeshStandardMaterial({ color: 0x2a0a16, roughness: 0.6 });
  const smileMat = new THREE.MeshStandardMaterial({ color: 0xffffff, emissive: 0xffffff, emissiveIntensity: 0.35 });
  const blush = new THREE.MeshBasicMaterial({ color: 0xff5f99, transparent: true, opacity: 0.35, depthWrite: false });

  // ---- head: a soft, slightly wide rounded shape
  const skull = new THREE.Mesh(new THREE.SphereGeometry(1, 96, 72), glass);
  skull.scale.set(1.25, 1.0, 1.05);
  head.add(skull);

  // ---- eyes
  const eyes = [];
  for (const side of [-1, 1]) {
    const eye = new THREE.Group();
    eye.position.set(side * 0.43, 0.14, 0.84);
    const ball = new THREE.Mesh(new THREE.SphereGeometry(0.3, 48, 32), white);
    ball.scale.set(1, 1.18, 0.62);
    eye.add(ball);
    const pivot = new THREE.Group();
    const pupil = new THREE.Mesh(new THREE.SphereGeometry(0.135, 32, 24), pupilMat);
    pupil.scale.set(1, 1.1, 0.5);
    pupil.position.z = 0.16;
    const shine = new THREE.Mesh(new THREE.SphereGeometry(0.042, 16, 12), smileMat);
    shine.position.set(0.045, 0.06, 0.215);
    pivot.add(pupil, shine);
    eye.add(pivot);
    head.add(eye);
    eyes.push({ eye, pivot });
  }

  // ---- mouth: a smile at rest, an open mouth while talking
  const smile = new THREE.Mesh(new THREE.TorusGeometry(0.15, 0.028, 12, 40, Math.PI * 0.8), smileMat);
  smile.rotation.z = Math.PI + Math.PI * 0.1;
  smile.position.set(0, -0.3, 0.98);
  head.add(smile);
  const mouth = new THREE.Mesh(new THREE.SphereGeometry(0.15, 32, 16), mouthMat);
  mouth.scale.set(1, 0.05, 0.3);
  mouth.position.set(0, -0.33, 0.95);
  head.add(mouth);

  // ---- cheeks
  for (const side of [-1, 1]) {
    const c = new THREE.Mesh(new THREE.CircleGeometry(0.13, 32), blush);
    c.position.set(side * 0.74, -0.2, 0.72);
    c.lookAt(side * 2.2, -0.6, 2.6);
    head.add(c);
  }

  // ---- antenna
  const stalk = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.03, 0.42, 12), glass);
  stalk.position.set(0.12, 1.15, 0);
  stalk.rotation.z = -0.18;
  head.add(stalk);
  const bulb = new THREE.Mesh(new THREE.SphereGeometry(0.1, 24, 16), glow);
  bulb.position.set(0.17, 1.39, 0);
  head.add(bulb);

  // ---- headphones (Notch loves music)
  const band = new THREE.Mesh(new THREE.TorusGeometry(1.31, 0.065, 16, 80, Math.PI), pink);
  band.position.y = 0.02;
  head.add(band);
  for (const side of [-1, 1]) {
    const cup = new THREE.Mesh(new THREE.CylinderGeometry(0.3, 0.3, 0.2, 40), pink);
    cup.rotation.z = Math.PI / 2;
    cup.position.set(side * 1.28, -0.02, 0);
    head.add(cup);
    const pad = new THREE.Mesh(new THREE.TorusGeometry(0.21, 0.06, 12, 32), glass);
    pad.rotation.y = Math.PI / 2;
    pad.position.set(side * 1.39, -0.02, 0);
    head.add(pad);
  }

  // ---- state
  const s = {
    lookX: 0, lookY: 0,            // where the cursor is (-1..1)
    travel: 0,                     // sideways travel speed (turns the head that way)
    scroll: 0,                     // scroll speed (nods)
    talking: false, thinking: false,
    mood: "neutral", moodUntil: 0,
    blinkAt: performance.now() + 2500, blinkT: 0,
    yaw: 0, pitch: 0, roll: 0, px: 0, py: 0, open: 0,
  };

  function resize() {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    renderer.setSize(w, h, false);
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
  }
  new ResizeObserver(resize).observe(canvas);
  resize();

  const lerp = (a, b, t) => a + (b - a) * t;
  let last = performance.now();
  const reduce = matchMedia("(prefers-reduced-motion: reduce)").matches;

  function frame(now) {
    requestAnimationFrame(frame);
    if (document.hidden) return;
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    const t = now / 1000;
    const k = 1 - Math.pow(0.0015, dt);

    // float
    root.position.y = reduce ? 0 : Math.sin(t * 1.5) * 0.07;
    root.rotation.z = reduce ? 0 : Math.sin(t * 0.9) * 0.025;

    // turn: toward the cursor, the way it's travelling, nodding with the scroll
    const thinkUp = s.thinking ? 0.35 : 0;
    s.yaw = lerp(s.yaw, s.lookX * 0.55 + s.travel * 0.6, k);
    // (rotation.x > 0 tips the face down: so a cursor below, or scrolling down, nods it down)
    s.pitch = lerp(s.pitch, s.lookY * 0.3 + s.scroll * 0.25 - thinkUp * 0.6, k);
    s.roll = lerp(s.roll, -s.travel * 0.18 + (s.thinking ? Math.sin(t * 2) * 0.06 : 0), k);
    head.rotation.set(s.pitch, s.yaw, s.roll);

    // pupils
    s.px = lerp(s.px, s.lookX * 0.22, k * 1.4);
    s.py = lerp(s.py, (s.thinking ? -0.32 : s.lookY * 0.2), k * 1.4);   // thinking: eyes up
    for (const e of eyes) { e.pivot.rotation.y = s.px * 1.6; e.pivot.rotation.x = s.py * 1.6; }

    // blink, and moods
    if (now > s.blinkAt) { s.blinkT = 1; s.blinkAt = now + 2200 + Math.random() * 3800; }
    s.blinkT = Math.max(0, s.blinkT - dt * 7);
    const happy = s.mood === "happy" && now < s.moodUntil;
    const surprised = s.mood === "surprised" && now < s.moodUntil;
    const lid = Math.sin(s.blinkT * Math.PI);
    for (const e of eyes) {
      const sy = surprised ? 1.15 : happy ? 0.55 : 1;
      e.eye.scale.set(surprised ? 1.1 : 1, Math.max(0.08, sy * (1 - lid * 0.92)), 1);
    }

    // mouth
    const target = s.talking ? 0.35 + 0.65 * Math.abs(Math.sin(t * 13 + Math.sin(t * 5) * 2)) : 0;
    s.open = lerp(s.open, target, 1 - Math.pow(0.0001, dt));
    mouth.scale.y = 0.05 + s.open * 0.55;
    mouth.visible = s.open > 0.04;
    smile.visible = !mouth.visible;
    smile.scale.setScalar(happy ? 1.25 : 1);

    // antenna glow
    glow.emissiveIntensity = s.thinking ? 1.2 + Math.sin(t * 10) * 1 : 1.3 + Math.sin(t * 2) * 0.3;
    bulb.position.y = 1.39 + (reduce ? 0 : Math.sin(t * 3) * 0.02);

    renderer.render(scene, camera);
  }
  requestAnimationFrame(frame);

  return {
    look(x, y) { s.lookX = Math.max(-1, Math.min(1, x)); s.lookY = Math.max(-1, Math.min(1, y)); },
    travel(v) { s.travel = Math.max(-1, Math.min(1, v)); },
    scroll(v) { s.scroll = Math.max(-1, Math.min(1, v)); },
    talk(on) { s.talking = on; },
    think(on) { s.thinking = on; },
    mood(name, ms = 1400) { s.mood = name; s.moodUntil = performance.now() + ms; },
  };
}
