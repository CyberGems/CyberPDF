// Desktop end-to-end runner. This repository has no npm manifest, so the
// script is invoked directly, like scripts/smoke.mjs:
//
//   node scripts/e2e.mjs            (Debug)
//   node scripts/e2e.mjs --release  (Release, the CI configuration)
//
// It builds and runs tests/CyberPDF.E2E, which launches the real CyberPDF.exe
// against a throwaway profile and drives it with real mouse and keyboard input.
import { spawnSync } from "node:child_process";
import { resolve } from "node:path";

const configuration = process.argv.includes("--release") ? "Release" : "Debug";
const project = resolve(import.meta.dirname, "../tests/CyberPDF.E2E/CyberPDF.E2E.csproj");

console.log(`e2e: running CyberPDF.E2E (${configuration})`);
const result = spawnSync(
  "dotnet",
  ["test", project, "--configuration", configuration, "--nologo", "--logger", "console;verbosity=normal"],
  { stdio: "inherit", timeout: 15 * 60 * 1000 }
);

if (result.error) {
  console.error(`e2e: FAIL - could not run dotnet test: ${result.error.message}`);
  process.exit(1);
}
if (result.status !== 0) {
  console.error(`e2e: FAIL - dotnet test exited with ${result.status}`);
  process.exit(result.status ?? 1);
}
console.log("e2e: all checks passed");
