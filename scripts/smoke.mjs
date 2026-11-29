// Fast, isolated and deterministic smoke check for the CyberPDF shell.
//
// 1. A minimal one-page PDF is written to a fresh temp directory.
// 2. `--diag --diag-out` must exit 0 and the report must show one page,
//    a language and a theme (startup, engine, settings load and diagnostics).
// 3. `--shot` must exit 0 and leave a non-empty PNG (self-painted UI path).
//
// Tray, hotkeys and interactive dialogs need a real desktop session and are
// covered by manual QA plus the screenshot probes; this script guards the
// startup contract that every other change depends on.
import { spawnSync } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";

const exe = resolve(import.meta.dirname, "../src/CyberPDF.UI/bin/Debug/net10.0-windows/CyberPDF.exe");
if (!existsSync(exe)) {
  console.error(`smoke: FAIL - CyberPDF.exe not found; run dotnet build CyberPDF.slnx first`);
  process.exit(1);
}

// The smoke launches its own first instance; a window already running would
// swallow every launch through the single-instance handoff and poison the
// assertions. Fail with an actionable message instead of confusing output.
const running = spawnSync("powershell", [
  "-NoProfile",
  "-Command",
  "if (Get-Process -Name CyberPDF -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }",
]);
if (running.status === 0) {
  console.error(`smoke: FAIL - a CyberPDF instance is running; close it (or taskkill /IM CyberPDF.exe /F) and rerun`);
  process.exit(1);
}

// Minimal but structurally valid one-page PDF; object offsets are computed
// while building so the xref table is exact.
function buildMinimalPdf() {
  const objects = [
    "<</Type/Catalog/Pages 2 0 R>>",
    "<</Type/Pages/Kids[3 0 R]/Count 1>>",
    "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]/Resources<</Font<</F1 4 0 R>>>>/Contents 5 0 R>>",
    "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
    "<</Length 44>>stream\nBT /F1 24 Tf 20 100 Td (smoke) Tj ET\nendstream",
  ];
  let body = "%PDF-1.4\n";
  const offsets = [];
  for (const [index, content] of objects.entries()) {
    offsets.push(body.length);
    body += `${index + 1} 0 obj\n${content}\nendobj\n`;
  }
  const xrefStart = body.length;
  let xref = `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
  for (const offset of offsets) {
    xref += `${String(offset).padStart(10, "0")} 00000 n \n`;
  }
  const trailer = `trailer\n<</Size ${objects.length + 1}/Root 1 0 R>>\nstartxref\n${xrefStart}\n%%EOF\n`;
  return Buffer.from(body + xref + trailer, "latin1");
}

const dir = mkdtempSync(join(tmpdir(), "cyberpdf-smoke-"));
const pdfPath = join(dir, "smoke.pdf");
const reportPath = join(dir, "report.txt");
const shotPath = join(dir, "shot.png");
let failures = 0;

function check(label, condition, detail = "") {
  if (condition) {
    console.log(`smoke: ok   - ${label}`);
  } else {
    failures++;
    console.error(`smoke: FAIL - ${label}${detail ? ` (${detail})` : ""}`);
  }
}

try {
  writeFileSync(pdfPath, buildMinimalPdf());

  const diag = spawnSync(exe, ["--diag", pdfPath, "--diag-out", reportPath], { timeout: 120_000 });
  check("diag run exits 0", diag.status === 0, `exit=${diag.status}`);
  const report = existsSync(reportPath) ? readFileSync(reportPath, "utf8") : "";
  check("diag report exists", report.length > 0);
  check("diag reports one page", report.includes("document         : 1 page(s)"), report.match(/document\s+:\s.*/)?.[0] ?? "missing");
  check("diag reports a language", /language\s+:\s+\w+/.test(report));
  check("diag reports a theme", /theme\s+:\s+\w+/.test(report));
  check("diag reports process memory", /process\s+:\s+private\s+\d+/.test(report));

  const shot = spawnSync(exe, ["--shot", shotPath, pdfPath], { timeout: 120_000 });
  check("shot run exits 0", shot.status === 0, `exit=${shot.status}`);
  check("shot leaves a non-empty PNG", existsSync(shotPath) && statSync(shotPath).size > 0);
} finally {
  rmSync(dir, { recursive: true, force: true });
}

if (failures > 0) {
  console.error(`smoke: ${failures} check(s) failed`);
  process.exit(1);
}
console.log("smoke: all checks passed");
