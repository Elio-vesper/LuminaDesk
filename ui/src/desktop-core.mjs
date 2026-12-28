const ARCHIVE_EXTS = new Set(["zip", "7z", "rar", "tar", "gz", "tgz", "bz2", "xz", "cab", "iso"]);
const IMAGE_EXTS = new Set(["png", "jpg", "jpeg", "webp", "gif", "bmp", "svg", "heic", "ico", "raw"]);
const VIDEO_EXTS = new Set(["mp4", "mkv", "mov", "avi", "webm", "flv", "wmv"]);
const AUDIO_EXTS = new Set(["mp3", "flac", "wav", "m4a", "ogg", "aac"]);
const DOC_EXTS = new Set(["doc", "docx", "rtf", "odt", "txt", "md"]);
const SHEET_EXTS = new Set(["xls", "xlsx", "csv", "ods"]);
const SLIDE_EXTS = new Set(["ppt", "pptx", "key", "odp"]);
const CODE_EXTS = new Set(["js", "mjs", "ts", "tsx", "py", "cs", "cpp", "c", "h", "rs", "go", "java", "html", "css", "json", "yml", "yaml", "ps1", "sh", "sql"]);

const SAFE_ICON_DATA_URI_RE = /^data:image\/(?:png|jpeg|webp|x-icon);base64,[A-Za-z0-9+/=]+$/;
let svgGradSeq = 1;

export function sanitizeIconDataUri(uri) {
  const s = String(uri ?? "").trim();
  return SAFE_ICON_DATA_URI_RE.test(s) ? s : "";
}

export function getFileExtension(name) {
  const clean = String(name || "").trim().toLowerCase();
  if (clean.endsWith(".tar.gz")) return "tgz";
  const idx = clean.lastIndexOf(".");
  if (idx <= 0 || idx === clean.length - 1) return "";
  return clean.slice(idx + 1);
}

export function classifyFileKind(item) {
  if (!item) return "file";
  if (item.isDirectory) return "folder";
  if (item.isApp) {
    const low = String(item.name || "").toLowerCase();
    if (low.includes("chatgpt") || low.includes("codex")) return "chatgpt";
    return "app";
  }
  const ext = getFileExtension(item.name);
  if (ARCHIVE_EXTS.has(ext)) return "archive";
  if (ext === "pdf") return "pdf";
  if (DOC_EXTS.has(ext)) return "doc";
  if (SHEET_EXTS.has(ext)) return "sheet";
  if (SLIDE_EXTS.has(ext)) return "slide";
  if (IMAGE_EXTS.has(ext)) return "image";
  if (VIDEO_EXTS.has(ext)) return "video";
  if (AUDIO_EXTS.has(ext)) return "audio";
  if (CODE_EXTS.has(ext)) return "code";
  if (ext === "exe" || ext === "lnk" || ext === "url") return "app";
  return "file";
}

function escapeBadge(text) {
  return String(text || "").replace(/[^A-Za-z0-9]/g, "").slice(0, 4).toUpperCase();
}

export function renderFileTypeSvg(kind, fileName = "") {
  const ext = getFileExtension(fileName);
  const badge = escapeBadge(ext || (kind === "archive" ? "ZIP" : kind));

  if (kind === "folder") {
    const uid = svgGradSeq++;
    return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <defs>
        <linearGradient id="macFolderBack${uid}" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#69C4FF"/>
          <stop offset="100%" stop-color="#2D9CFF"/>
        </linearGradient>
        <linearGradient id="macFolderFront${uid}" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#58BDFF"/>
          <stop offset="100%" stop-color="#0B84FF"/>
        </linearGradient>
      </defs>
      <path d="M6 17a6 6 0 0 1 6-6h13.5c2.2 0 4.2 1.2 5.3 3l1.7 2.8H52a6 6 0 0 1 6 6v24a6 6 0 0 1-6 6H12a6 6 0 0 1-6-6V17Z" fill="url(#macFolderBack${uid})"/>
      <rect x="6" y="21" width="52" height="32" rx="6" fill="url(#macFolderFront${uid})"/>
      <path d="M8 22.5h48" stroke="rgba(255,255,255,0.45)" stroke-width="1.2"/>
    </svg>`;
  }

  if (kind === "archive") {
    // Crisp macOS Sonoma Blue Zipper Archive Icon
    const uid = svgGradSeq++;
    const label = badge || "ZIP";
    return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <defs>
        <linearGradient id="macArchiveBlue${uid}" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#63C5FF"/>
          <stop offset="48%" stop-color="#2EA3FF"/>
          <stop offset="100%" stop-color="#007AFF"/>
        </linearGradient>
        <linearGradient id="macArchiveSheet${uid}" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#EFF8FF"/>
          <stop offset="100%" stop-color="#CBE8FF"/>
        </linearGradient>
      </defs>
      <rect x="10" y="6" width="44" height="52" rx="10" fill="url(#macArchiveBlue${uid})"/>
      <rect x="11" y="7" width="42" height="50" rx="9" stroke="rgba(255,255,255,0.42)" stroke-width="1.2"/>
      <!-- Zipper track -->
      <rect x="29.5" y="7" width="5" height="27" rx="2" fill="rgba(10,36,80,0.28)"/>
      <path d="M30 11h2M32 14h2M30 17h2M32 20h2M30 23h2M32 26h2" stroke="#EAF6FF" stroke-width="1.6" stroke-linecap="round"/>
      <!-- Zipper pull tab -->
      <rect x="27.5" y="28" width="9" height="10" rx="3" fill="url(#macArchiveSheet${uid})" stroke="rgba(0,75,168,0.35)" stroke-width="1"/>
      <circle cx="32" cy="34.5" r="1.5" fill="#007AFF"/>
      <!-- Format pill -->
      <rect x="17" y="42.5" width="30" height="11" rx="5.5" fill="rgba(255,255,255,0.92)"/>
      <text x="32" y="50.3" text-anchor="middle" fill="#0063D1" font-size="8.2" font-weight="800" font-family="Segoe UI, sans-serif">${label}</text>
    </svg>`;
  }

  if (kind === "chatgpt") {
    return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <rect width="64" height="64" rx="16" fill="#10A37F"/>
      <g fill="none" stroke="#FFFFFF" stroke-width="3.4" stroke-linecap="round" stroke-linejoin="round">
        <circle cx="32" cy="32" r="7.2"/>
        <path d="M32 13.5c4.8 0 8.6 3.8 8.6 8.6v6M48.1 22.8c2.4 4.1.9 9.4-3.2 11.8l-5.2 2.9M48.1 41.2c-2.4 4.1-7.7 5.6-11.8 3.2l-5.2-3M32 50.5c-4.8 0-8.6-3.8-8.6-8.6v-6M15.9 41.2c-2.4-4.1-.9-9.4 3.2-11.8l5.2-2.9M15.9 22.8c2.4-4.1 7.7-5.6 11.8-3.2l5.2 3"/>
      </g>
    </svg>`;
  }

  if (kind === "word-hero") {
    const uid = svgGradSeq++;
    return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <defs>
        <linearGradient id="wordHero${uid}" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" stop-color="#4EA1FF"/>
          <stop offset="100%" stop-color="#1D4ED8"/>
        </linearGradient>
      </defs>
      <rect x="8" y="6" width="48" height="52" rx="11" fill="url(#wordHero${uid})"/>
      <path d="M20 21h24M20 29h24M20 37h16" stroke="rgba(255,255,255,0.34)" stroke-width="3.2" stroke-linecap="round"/>
      <rect x="10" y="22" width="30" height="30" rx="8" fill="#1E40AF" stroke="rgba(255,255,255,0.42)" stroke-width="1.3"/>
      <text x="25" y="43" text-anchor="middle" fill="#FFFFFF" font-size="18.5" font-weight="800" font-family="Segoe UI, sans-serif">W</text>
    </svg>`;
  }

  if (kind === "pdf-hero") {
    const uid = svgGradSeq++;
    return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <defs>
        <linearGradient id="pdfHero${uid}" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" stop-color="#F87171"/>
          <stop offset="100%" stop-color="#DC2626"/>
        </linearGradient>
      </defs>
      <rect x="8" y="6" width="48" height="52" rx="11" fill="url(#pdfHero${uid})"/>
      <path d="M20 20h24M20 28h16" stroke="rgba(255,255,255,0.40)" stroke-width="3.2" stroke-linecap="round"/>
      <rect x="13" y="33" width="38" height="19" rx="7" fill="#991B1B" stroke="rgba(255,255,255,0.38)" stroke-width="1.2"/>
      <text x="32" y="46.5" text-anchor="middle" fill="#FFFFFF" font-size="13.5" font-weight="800" font-family="Segoe UI, sans-serif">PDF</text>
    </svg>`;
  }

  const palette = {
    pdf: ["#FF6B6B", "#DC2626", "PDF"],
    doc: ["#4EA1FF", "#1D4ED8", badge || "DOC"],
    sheet: ["#34D399", "#059669", badge || "XLS"],
    slide: ["#FB923C", "#EA580C", badge || "PPT"],
    image: ["#A78BFA", "#7C3AED", badge || "IMG"],
    video: ["#F472B6", "#DB2777", badge || "VID"],
    audio: ["#FB7185", "#E11D48", badge || "AUD"],
    code: ["#38BDF8", "#0284C7", badge || "CODE"],
    app: ["#818CF8", "#4F46E5", badge || "APP"],
    file: ["#94A3B8", "#475569", badge || "FILE"],
  }[kind] || ["#94A3B8", "#475569", badge || "FILE"];

  return `<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
    <path d="M13 8a6 6 0 0 1 6-6h20l12 12v42a6 6 0 0 1-6 6H19a6 6 0 0 1-6-6V8Z" fill="#F8FAFC" stroke="rgba(15,23,42,0.12)" stroke-width="1.2"/>
    <path d="M39 2v10a2 2 0 0 0 2 2h10L39 2Z" fill="#E2E8F0"/>
    <rect x="17" y="39" width="30" height="13" rx="6.5" fill="${palette[1]}"/>
    <text x="32" y="48.2" text-anchor="middle" fill="#FFFFFF" font-size="8" font-weight="700" font-family="Segoe UI, sans-serif">${palette[2]}</text>
    <rect x="19" y="21" width="18" height="3" rx="1.5" fill="${palette[0]}" opacity="0.65"/>
    <rect x="19" y="28" width="24" height="3" rx="1.5" fill="#CBD5E1"/>
  </svg>`;
}

export function buildCalendarGrid(year, monthIndex, todayDate = new Date()) {
  const firstDay = new Date(year, monthIndex, 1);
  // Monday-first week offset (0 = Mon ... 6 = Sun)
  const startOffset = (firstDay.getDay() + 6) % 7;
  const daysInMonth = new Date(year, monthIndex + 1, 0).getDate();
  const prevMonthDays = new Date(year, monthIndex, 0).getDate();

  const ty = todayDate.getFullYear();
  const tm = todayDate.getMonth();
  const td = todayDate.getDate();

  const cells = [];
  for (let i = 0; i < 42; i++) {
    let cellYear = year;
    let cellMonth = monthIndex;
    let day;
    let inMonth = true;

    if (i < startOffset) {
      day = prevMonthDays - startOffset + i + 1;
      inMonth = false;
      cellMonth = monthIndex - 1;
      if (cellMonth < 0) {
        cellMonth = 11;
        cellYear -= 1;
      }
    } else if (i >= startOffset + daysInMonth) {
      day = i - (startOffset + daysInMonth) + 1;
      inMonth = false;
      cellMonth = monthIndex + 1;
      if (cellMonth > 11) {
        cellMonth = 0;
        cellYear += 1;
      }
    } else {
      day = i - startOffset + 1;
    }

    cells.push({
      year: cellYear,
      month: cellMonth,
      day,
      inMonth,
      isToday: cellYear === ty && cellMonth === tm && day === td,
      isWeekend: i % 7 >= 5,
    });
  }

  return { year, monthIndex, cells };
}

export function formatIsoDate(year, monthIndex, day) {
  const y = String(year).padStart(4, "0");
  const m = String(monthIndex + 1).padStart(2, "0");
  const d = String(day).padStart(2, "0");
  return `${y}-${m}-${d}`;
}

export function getEventsForDate(importantDays, year, monthIndex, day) {
  if (!Array.isArray(importantDays) || importantDays.length === 0) return [];
  const iso = formatIsoDate(year, monthIndex, day);
  const mmdd = iso.slice(5);
  return importantDays.filter((ev) => {
    if (!ev || typeof ev.date !== "string") return false;
    if (ev.repeatYearly) return ev.date.slice(5) === mmdd;
    return ev.date === iso;
  });
}

export function computeUpcomingDays(importantDays, todayDate = new Date()) {
  if (!Array.isArray(importantDays) || importantDays.length === 0) return [];
  const startToday = new Date(todayDate.getFullYear(), todayDate.getMonth(), todayDate.getDate());
  const msPerDay = 86_400_000;

  return importantDays
    .map((ev) => {
      if (!ev || typeof ev.date !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(ev.date)) return null;
      const [y, m, d] = ev.date.split("-").map(Number);
      let target;
      if (ev.repeatYearly) {
        target = new Date(startToday.getFullYear(), m - 1, d);
        if (target < startToday) {
          target = new Date(startToday.getFullYear() + 1, m - 1, d);
        }
      } else {
        target = new Date(y, m - 1, d);
      }
      const diffDays = Math.round((target.getTime() - startToday.getTime()) / msPerDay);
      return { ...ev, diffDays };
    })
    .filter(Boolean)
    .sort((a, b) => {
      const aFuture = a.diffDays >= 0 ? 0 : 1;
      const bFuture = b.diffDays >= 0 ? 0 : 1;
      if (aFuture !== bFuture) return aFuture - bFuture;
      return Math.abs(a.diffDays) - Math.abs(b.diffDays);
    });
}
