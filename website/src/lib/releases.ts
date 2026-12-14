export type PlatformId = 'windows' | 'android' | 'linux' | 'ios';

export interface PlatformRelease {
  id: PlatformId;
  name: string;
  tagline: string;
  version: string;
  downloadUrl: string;
  releaseUrl: string;
  assetName: string;
  sizeLabel: string;
  installHint: string;
  requirements: string;
}

const REPO = 'nzizajules123/windows-notch';
const BASE_DL = `https://github.com/${REPO}/releases/download`;
const BASE_TAG = `https://github.com/${REPO}/releases/tag`;

export const DEFAULT_RELEASES: Record<PlatformId, PlatformRelease> = {
  windows: {
    id: 'windows',
    name: 'Windows',
    tagline: 'Desktop Dynamic Island + PC-to-Phone Calling',
    version: 'v1.30.0',
    downloadUrl: `${BASE_DL}/v1.30.0/WindowsNotch-v1.30.0-win-x64.zip`,
    releaseUrl: `${BASE_TAG}/v1.30.0`,
    assetName: 'WindowsNotch-v1.30.0-win-x64.zip',
    sizeLabel: '~70 MB',
    installHint: 'Unzip anywhere and launch WindowsNotch.exe — auto-updates from GitHub.',
    requirements: 'Windows 10 / 11 (64-bit)',
  },
  android: {
    id: 'android',
    name: 'Android',
    tagline: 'Notch Island + Live Camera Search + Scheduled Calls',
    version: 'v1.14.0',
    downloadUrl: `${BASE_DL}/android-v1.14.0/NotchIsland-android-v1.14.0.apk`,
    releaseUrl: `${BASE_TAG}/android-v1.14.0`,
    assetName: 'NotchIsland-android-v1.14.0.apk',
    sizeLabel: 'Direct APK',
    installHint: 'Install the APK, enable Accessibility & Permissions, and pair with your PC.',
    requirements: 'Android 8.0+ (API 26+)',
  },
  linux: {
    id: 'linux',
    name: 'Linux',
    tagline: 'Floating Island with Weather, Media & Voice AI',
    version: 'v1.2.0',
    downloadUrl: `${BASE_TAG}/linux-v1.2.0`,
    releaseUrl: `${BASE_TAG}/linux-v1.2.0`,
    assetName: 'Linux Release',
    sizeLabel: 'Open Source',
    installHint: 'Download the latest Linux build or package from the release page.',
    requirements: 'Ubuntu / Fedora / Arch (X11 & Wayland)',
  },
  ios: {
    id: 'ios',
    name: 'iOS',
    tagline: 'Notch Island Companion (.ipa)',
    version: 'v1.0.0',
    downloadUrl: `https://github.com/${REPO}/actions/workflows/ios.yml`,
    releaseUrl: `https://github.com/${REPO}/releases`,
    assetName: 'NotchIsland-unsigned.ipa',
    sizeLabel: 'Sideload IPA',
    installHint: 'Install unsigned .ipa via AltStore or Sideloadly with your Apple ID.',
    requirements: 'iOS 16+ (Dynamic Island / Notch)',
  },
};

export function detectPlatform(): PlatformId {
  if (typeof navigator === 'undefined') return 'windows';
  const ua = navigator.userAgent.toLowerCase();
  if (/android/.test(ua)) return 'android';
  if (/iphone|ipad|ipod/.test(ua)) return 'ios';
  if (/linux/.test(ua) && !/android/.test(ua)) return 'linux';
  return 'windows';
}

function formatBytes(bytes: number): string {
  if (!bytes || bytes <= 0) return '';
  const mb = bytes / (1024 * 1024);
  return `${mb.toFixed(1)} MB`;
}

export async function fetchLatestReleases(): Promise<Record<PlatformId, PlatformRelease>> {
  const result: Record<PlatformId, PlatformRelease> = {
    windows: { ...DEFAULT_RELEASES.windows },
    android: { ...DEFAULT_RELEASES.android },
    linux: { ...DEFAULT_RELEASES.linux },
    ios: { ...DEFAULT_RELEASES.ios },
  };

  try {
    const resp = await fetch(`https://api.github.com/repos/${REPO}/releases?per_page=25`, {
      headers: { Accept: 'application/vnd.github+json' },
    });
    if (!resp.ok) return result;
    const list: Array<{
      tag_name?: string;
      html_url?: string;
      draft?: boolean;
      prerelease?: boolean;
      assets?: Array<{ name: string; browser_download_url: string; size: number }>;
    }> = await resp.json();

    let gotWin = false;
    let gotAndroid = false;
    let gotLinux = false;

    for (const rel of list) {
      if (rel.draft || rel.prerelease) continue;
      const tag = rel.tag_name ?? '';
      const assets = rel.assets ?? [];

      if (!gotWin && /^v\d+\.\d+/.test(tag)) {
        const zip = assets.find((a) => a.name.toLowerCase().endsWith('.zip'));
        result.windows = {
          ...result.windows,
          version: tag,
          releaseUrl: rel.html_url ?? result.windows.releaseUrl,
          downloadUrl: zip?.browser_download_url ?? rel.html_url ?? result.windows.downloadUrl,
          assetName: zip?.name ?? result.windows.assetName,
          sizeLabel: zip ? formatBytes(zip.size) : result.windows.sizeLabel,
        };
        gotWin = true;
      } else if (!gotAndroid && tag.startsWith('android-v')) {
        const apk = assets.find((a) => a.name.toLowerCase().endsWith('.apk'));
        result.android = {
          ...result.android,
          version: tag.replace('android-', ''),
          releaseUrl: rel.html_url ?? result.android.releaseUrl,
          downloadUrl: apk?.browser_download_url ?? rel.html_url ?? result.android.downloadUrl,
          assetName: apk?.name ?? result.android.assetName,
          sizeLabel: apk ? formatBytes(apk.size) : result.android.sizeLabel,
        };
        gotAndroid = true;
      } else if (!gotLinux && tag.startsWith('linux-v')) {
        const asset = assets[0];
        result.linux = {
          ...result.linux,
          version: tag.replace('linux-', ''),
          releaseUrl: rel.html_url ?? result.linux.releaseUrl,
          downloadUrl: asset?.browser_download_url ?? rel.html_url ?? result.linux.downloadUrl,
          assetName: asset?.name ?? 'Linux Release',
          sizeLabel: asset ? formatBytes(asset.size) : result.linux.sizeLabel,
        };
        gotLinux = true;
      }
      if (gotWin && gotAndroid && gotLinux) break;
    }
  } catch {
    // Keep up-to-date static fallbacks silently
  }

  return result;
}
