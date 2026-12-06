// Avvia `ng serve` sulla porta assegnata da Aspire (variabile PORT), in modo cross-platform.
// Fuori da Aspire usa la porta di default 4200.
import { spawn } from 'node:child_process';

const port = process.env.PORT ?? '4200';
const args = ['serve', '--port', port, ...process.argv.slice(2)];

const child = spawn('ng', args, { stdio: 'inherit', shell: true });

for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => child.kill(signal));
}

child.on('exit', (code) => process.exit(code ?? 0));
