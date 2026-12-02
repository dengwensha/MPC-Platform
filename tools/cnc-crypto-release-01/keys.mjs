// Release tooling only. No import from MPC or CNC runtime.
import fs from 'node:fs';
import { ed25519 } from './deps/node_modules/@noble/curves/ed25519.js';
const input=JSON.parse(fs.readFileSync(process.argv[2],'utf8'));
function admit(hex) {
  if (!/^[0-9a-f]{64}$/.test(hex)) return false;
  try {
    const p=ed25519.Point.fromBytes(Buffer.from(hex,'hex'),false);
    return !p.isSmallOrder() && p.isTorsionFree() && Buffer.from(p.toBytes()).toString('hex')===hex;
  } catch (e) { if (e instanceof Error) return false; throw e; }
}
const admitted=new Map();
const rows=input.vectors.map(v=>{
  if (!admitted.has(v.key)) admitted.set(v.key,admit(v.key));
  const ok=admitted.get(v.key);
  return {id:v.id,keyAdmitted:ok,verified:ok && /^[0-9a-f]{128}$/.test(v.signature) && ed25519.verify(Buffer.from(v.signature,'hex'),Buffer.from(v.message,'hex'),Buffer.from(v.key,'hex'),{zip215:false})};
});
fs.writeFileSync(process.argv[3],JSON.stringify(rows,null,2)+'\n');
