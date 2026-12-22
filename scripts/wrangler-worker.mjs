// Shared shutdown for the `npx wrangler dev` stack every smoke gate starts.
//
// Under `npx` (npm exec) the worker is a small tree: npm exec → shell → node
// wrangler → esbuild (bundler) + workerd (runtime). Signalling the npx process
// alone stops the tree on macOS, but on the Linux runner the shell and
// everything below it outlive the signal — the survivors keep the stdout/stderr
// pipes open, so a gate that already printed its PASS line never lets node
// exit (CHIGA-D-120: the acceptance gate hung for two hours on the hosted
// runner this way). Walk the process table and signal the descendants before
// the root.

import { spawnSync } from 'node:child_process';

function workerDescendants(rootPid) {
  let table = '';
  try {
    table = spawnSync('ps', ['-A', '-o', 'pid=,ppid='], { encoding: 'utf8' }).stdout || '';
  } catch {
    table = '';
  }
  const children = new Map();
  for (const line of table.split('\n')) {
    const parts = line.trim().split(/\s+/);
    if (parts.length !== 2) {
      continue;
    }
    const pid = Number(parts[0]);
    const ppid = Number(parts[1]);
    if (!Number.isInteger(pid) || !Number.isInteger(ppid) || pid <= 0) {
      continue;
    }
    if (!children.has(ppid)) {
      children.set(ppid, []);
    }
    children.get(ppid).push(pid);
  }
  const descendants = [];
  const stack = [rootPid];
  while (stack.length > 0) {
    for (const pid of children.get(stack.pop()) || []) {
      descendants.push(pid);
      stack.push(pid);
    }
  }
  return descendants.reverse();
}

/**
 * Signal a wrangler dev child (the process
 * `spawn('npx', ['--yes', 'wrangler', 'dev', ...])` returns) together with
 * every process below it.
 */
export function stopWranglerTree(proc, signal) {
  if (!proc || !proc.pid) {
    return;
  }
  for (const pid of workerDescendants(proc.pid)) {
    try {
      process.kill(pid, signal);
    } catch {
      // already gone
    }
  }
  try {
    proc.kill(signal);
  } catch {
    // already gone
  }
}
