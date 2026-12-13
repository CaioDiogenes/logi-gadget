// Claude Code status line command. Claude Code sends session JSON on stdin; this
// saves the plan usage for LogiGadget and prints a short line for the terminal.
const fs = require("fs");
const path = require("path");

const file = process.argv[2] || path.join(process.env.APPDATA, "LogiGadget", "claude-usage.json");

const readJson = (text) => { try { return JSON.parse(text) ?? {}; } catch { return {}; } };
const limits = readJson(fs.readFileSync(0, "utf8")).rate_limits ?? {};

let saved = {};
try { saved = readJson(fs.readFileSync(file, "utf8")); } catch { }

// Several sessions can be open, and an idle one may report old numbers. Within one
// window usage only grows, so keep the higher value; otherwise the later window wins.
const SAME_WINDOW_SECONDS = 300;
let changed = false;
for (const key of ["five_hour", "seven_day"]) {
  const now = limits[key];
  if (typeof now?.used_percentage !== "number" || typeof now.resets_at !== "number") continue;
  const old = saved[key];
  const gap = old ? now.resets_at - old.resets_at : Infinity;
  const isStale = gap < -SAME_WINDOW_SECONDS
    || (gap <= SAME_WINDOW_SECONDS && now.used_percentage < old.used_percentage);
  if (isStale) continue;
  saved[key] = {
    used_percentage: now.used_percentage,
    resets_at: now.resets_at,
    updated_at: Math.floor(Date.now() / 1000),
  };
  changed = true;
}

if (changed) {
  try {
    fs.mkdirSync(path.dirname(file), { recursive: true });
    const temp = `${file}.${process.pid}.tmp`;
    fs.writeFileSync(temp, JSON.stringify(saved));
    fs.renameSync(temp, file); // Atomic, so the gadget never reads half a file.
  } catch { } // The next update will try again.
}

const label = (key, name) => saved[key] && saved[key].resets_at * 1000 > Date.now()
  ? `${name} ${Math.round(saved[key].used_percentage)}%` : null;
console.log([label("five_hour", "5h"), label("seven_day", "week")].filter(Boolean).join(" · "));
