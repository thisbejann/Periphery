// PreToolUse hook: refuse file edits that would land on `main`.
// Shipping work gets its own branch off main; see "Pull requests" in CLAUDE.md.
// Untracked notes outside the code folders (research, artifacts) stay writable on main.
import { execFileSync } from "node:child_process";
import { existsSync } from "node:fs";
import path from "node:path";

const input = JSON.parse(await new Promise((resolve) => {
  let data = "";
  process.stdin.on("data", (chunk) => (data += chunk));
  process.stdin.on("end", () => resolve(data || "{}"));
}));

const target = input.tool_input?.file_path ?? input.tool_input?.notebook_path;
if (!target) process.exit(0);

const file = path.resolve(input.cwd ?? process.cwd(), target);
let dir = path.dirname(file);
while (!existsSync(dir) && path.dirname(dir) !== dir) dir = path.dirname(dir);

const git = (...args) => execFileSync("git", ["-C", dir, ...args], { encoding: "utf8", stdio: ["ignore", "pipe", "ignore"] }).trim();

let branch, prefix;
try {
  branch = git("rev-parse", "--abbrev-ref", "HEAD");
  prefix = git("rev-parse", "--show-prefix");
} catch {
  process.exit(0);
}
if (branch !== "main") process.exit(0);

const rel = prefix + path.relative(dir, file).split(path.sep).join("/");
if (!/^(src|tests|tools|\.claude)\//.test(rel)) {
  try {
    git("ls-files", "--error-unmatch", "--", file);
  } catch {
    process.exit(0);
  }
}

console.error(
  `Blocked: '${rel}' is on main. Shipping work goes on its own branch off main, ` +
    "or in a worktree for a ticket (/ticket <n>). See 'Pull requests' in CLAUDE.md."
);
process.exit(2);
