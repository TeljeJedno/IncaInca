// Payment backend for the game (Payten MSU, Hosted Payment Page).
// The game NEVER sees the merchant credentials: it only asks this server for a payment link and then waits
// until this server has confirmed the payment with the gateway (QUERYTRANSACTION).
//
//   POST /api/create-payment   -> { orderId, paymentUrl }      (SESSIONTOKEN at the gateway)
//   GET  /api/status?orderId=  -> { status: pending|paid|failed|expired|consumed }
//   POST /api/consume          -> { ok }                        (the game takes the paid continue exactly once)
//   POST|GET /pay/return       -> the gateway sends the player's browser here after the payment
//
// Run:  node server.js      (needs Node 18+, no npm packages).  Config: .env (see .env.example).
// MOCK=1 simulates the gateway locally so the whole flow can be tried without any credentials.

const http = require('http');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

// ------------------------------------------------------------------ config
function loadEnv() {
  const file = path.join(__dirname, '.env');
  if (!fs.existsSync(file)) return;
  for (const line of fs.readFileSync(file, 'utf8').split(/\r?\n/)) {
    const m = line.match(/^\s*([A-Z0-9_]+)\s*=\s*(.*)\s*$/);
    if (m && !line.trim().startsWith('#') && process.env[m[1]] === undefined) process.env[m[1]] = m[2].replace(/^"(.*)"$/, '$1');
  }
}
loadEnv();
const cfg = {
  port: parseInt(process.env.PORT || '3000', 10),
  publicUrl: (process.env.PUBLIC_URL || '').replace(/\/$/, ''),         // where the player's browser reaches THIS server
  mock: process.env.MOCK === '1',
  apiUrl: process.env.MSU_API_URL || 'https://entegrasyon.asseco-see.com.tr/msu/api/v2',
  hppUrl: process.env.MSU_HPP_URL || 'https://entegrasyon.asseco-see.com.tr/chipcard/pay3d/',
  merchant: process.env.MSU_MERCHANT || '',
  user: process.env.MSU_MERCHANTUSER || '',
  password: process.env.MSU_MERCHANTPASSWORD || '',
  secretKey: process.env.MSU_SECRET_KEY || '',                           // optional: enables the sdSha512 check
  amount: process.env.CONTINUE_AMOUNT || '99.00',
  currency: process.env.CONTINUE_CURRENCY || 'RSD',
  orderPrefix: process.env.ORDER_PREFIX || 'team-',
  orderTtlMs: 30 * 60 * 1000,
};
const base = () => cfg.publicUrl || `http://localhost:${cfg.port}`;

// ------------------------------------------------------------------ orders (in memory)
const orders = new Map(); // orderId -> { status, sessionToken, created, customer, detail }
function cleanup() { const now = Date.now(); for (const [id, o] of orders) if (now - o.created > cfg.orderTtlMs * 2) orders.delete(id); }
setInterval(cleanup, 60 * 1000).unref();

// ------------------------------------------------------------------ gateway calls
async function msu(params) {
  const body = new URLSearchParams({ MERCHANTUSER: cfg.user, MERCHANTPASSWORD: cfg.password, MERCHANT: cfg.merchant, ...params });
  const res = await fetch(cfg.apiUrl, { method: 'POST', headers: { 'content-type': 'application/x-www-form-urlencoded' }, body });
  const text = await res.text();
  try { return JSON.parse(text); } catch { throw new Error('Gateway answered with non-JSON (' + res.status + '): ' + text.slice(0, 200)); }
}

async function createSession(orderId, customer) {
  const r = await msu({
    ACTION: 'SESSIONTOKEN',
    SESSIONTYPE: 'PAYMENTSESSION',
    MERCHANTPAYMENTID: orderId,
    AMOUNT: cfg.amount,
    CURRENCY: cfg.currency,
    CUSTOMER: customer,
    CUSTOMEREMAIL: process.env.CUSTOMER_EMAIL || 'player@example.com',
    CUSTOMERNAME: process.env.CUSTOMER_NAME || 'Game Player',
    CUSTOMERPHONE: process.env.CUSTOMER_PHONE || '+38160000000',
    RETURNURL: `${base()}/pay/return`,
    SESSIONEXPIRY: '1h',
    LANGUAGE: 'en',
  });
  if (!r.sessionToken) throw new Error('No sessionToken from gateway: ' + JSON.stringify(r).slice(0, 300));
  return r.sessionToken;
}

// true = paid, false = not (yet) paid; asks the gateway directly - the browser redirect alone is never trusted
async function queryPaid(orderId) {
  const r = await msu({ ACTION: 'QUERYTRANSACTION', MERCHANTPAYMENTID: orderId });
  if (process.env.DEBUG) console.log('QUERYTRANSACTION', orderId, JSON.stringify(r));
  const txs = Array.isArray(r.transactionList) ? r.transactionList : Array.isArray(r.transactions) ? r.transactions : null;
  if (txs) return txs.some(t => String(t.responseCode) === '00');
  return String(r.responseCode) === '00' && !!(r.pgTranId || r.transactionStatus || r.transaction);
}

function signatureOk(p, sessionToken) {
  if (!cfg.secretKey || !p.sdSha512) return true; // not configured: rely on QUERYTRANSACTION
  const parts = [p.merchantPaymentId, p.customerId, sessionToken, p.responseCode, p.random, cfg.secretKey];
  for (const sep of ['', '|']) {
    const h = crypto.createHash('sha512').update(parts.join(sep)).digest('base64');
    const hx = crypto.createHash('sha512').update(parts.join(sep)).digest('hex');
    if (h === p.sdSha512 || hx.toLowerCase() === String(p.sdSha512).toLowerCase()) return true;
  }
  return false;
}

// ------------------------------------------------------------------ helpers
const json = (res, code, obj) => { res.writeHead(code, { 'content-type': 'application/json', 'cache-control': 'no-store' }); res.end(JSON.stringify(obj)); };
const html = (res, code, body) => { res.writeHead(code, { 'content-type': 'text/html; charset=utf-8' }); res.end(body); };
const readBody = req => new Promise((ok, no) => { let d = ''; req.on('data', c => { d += c; if (d.length > 1e6) req.destroy(); }); req.on('end', () => ok(d)); req.on('error', no); });
const page = (title, text, good) => `<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${title}</title>
<body style="margin:0;display:grid;place-items:center;height:100vh;background:#0b1020;color:#fff;font:20px system-ui">
<div style="text-align:center;max-width:520px;padding:24px"><div style="font-size:64px">${good ? '✅' : '❌'}</div><h1>${title}</h1><p style="opacity:.8">${text}</p></div></body>`;

function newOrderId() { return `${cfg.orderPrefix}${Date.now()}-${crypto.randomBytes(3).toString('hex')}`; }

async function settle(orderId, returned) {
  const o = orders.get(orderId);
  if (!o || o.status === 'paid' || o.status === 'consumed') return o;
  if (cfg.mock) return o;
  try {
    if (returned && !signatureOk(returned, o.sessionToken)) { o.status = 'failed'; o.detail = 'bad signature'; return o; }
    if (await queryPaid(orderId)) o.status = 'paid';
    else if (returned && returned.responseCode && String(returned.responseCode) !== '00') { o.status = 'failed'; o.detail = returned.responseMsg || returned.responseCode; }
  } catch (e) { o.detail = String(e.message || e); }
  return o;
}

// ------------------------------------------------------------------ routes
const server = http.createServer(async (req, res) => {
  const url = new URL(req.url, base());
  try {
    if (req.method === 'POST' && url.pathname === '/api/create-payment') {
      const body = JSON.parse((await readBody(req)) || '{}');
      const orderId = newOrderId();
      const customer = String(body.customer || 'player').replace(/[^\w.-]/g, '').slice(0, 40) || 'player';
      let sessionToken, paymentUrl;
      if (cfg.mock) { sessionToken = 'mock-' + crypto.randomBytes(6).toString('hex'); paymentUrl = `${base()}/mock/pay/${orderId}`; }
      else { sessionToken = await createSession(orderId, customer); paymentUrl = cfg.hppUrl + sessionToken; }
      orders.set(orderId, { status: 'pending', sessionToken, created: Date.now(), customer });
      console.log('order', orderId, cfg.mock ? '(mock)' : '');
      return json(res, 200, { orderId, paymentUrl });
    }

    if (req.method === 'GET' && url.pathname === '/api/status') {
      const id = url.searchParams.get('orderId') || '';
      const o = orders.get(id);
      if (!o) return json(res, 404, { status: 'unknown' });
      if (o.status === 'pending') {
        if (Date.now() - o.created > cfg.orderTtlMs) o.status = 'expired';
        else await settle(id, null);       // the player may have closed the tab before the redirect: ask the gateway
      }
      return json(res, 200, { status: o.status, detail: o.detail || '' });
    }

    if (req.method === 'POST' && url.pathname === '/api/consume') {
      const body = JSON.parse((await readBody(req)) || '{}');
      const o = orders.get(String(body.orderId || ''));
      if (!o || o.status !== 'paid') return json(res, 409, { ok: false });   // idempotent: a second call never pays out twice
      o.status = 'consumed';
      return json(res, 200, { ok: true });
    }

    if (url.pathname === '/pay/return') {            // the browser comes back from the hosted payment page
      let p = Object.fromEntries(url.searchParams);
      if (req.method === 'POST') p = { ...p, ...Object.fromEntries(new URLSearchParams(await readBody(req))) };
      const id = p.merchantPaymentId || p.MERCHANTPAYMENTID || '';
      const o = await settle(id, p);
      if (o && (o.status === 'paid' || o.status === 'consumed'))
        return html(res, 200, page('Payment received', 'You can close this tab and go back to the game - it continues by itself.', true));
      return html(res, 200, page('Payment not completed', (o && o.detail) ? String(o.detail) : 'Go back to the game and try again.', false));
    }

    // ---- mock gateway page (MOCK=1 only)
    if (cfg.mock && url.pathname.startsWith('/mock/pay/')) {
      const id = url.pathname.split('/').pop();
      if (req.method === 'POST') {
        const o = orders.get(id); const ok = new URLSearchParams(await readBody(req)).get('result') === 'pay';
        if (o && o.status === 'pending') o.status = ok ? 'paid' : 'failed';
        return html(res, 200, page(ok ? 'Payment received' : 'Payment declined', ok ? 'Back to the game.' : 'Card declined (mock).', ok));
      }
      return html(res, 200, `<!doctype html><meta charset="utf-8"><body style="font:20px system-ui;background:#0b1020;color:#fff;display:grid;place-items:center;height:100vh">
<form method="post"><h2>Mock payment page</h2><p>Order ${id}<br>${cfg.amount} ${cfg.currency}</p>
<button name="result" value="pay" style="font-size:20px;padding:10px 24px">Pay (test)</button>
<button name="result" value="decline" style="font-size:20px;padding:10px 24px">Decline</button></form>`);
    }

    if (url.pathname === '/health') return json(res, 200, { ok: true, mock: cfg.mock });
    json(res, 404, { error: 'not found' });
  } catch (e) {
    console.error(e);
    json(res, 500, { error: String(e.message || e) });
  }
});

server.listen(cfg.port, () => {
  console.log(`Payment backend on ${base()}  [${cfg.mock ? 'MOCK gateway' : 'Payten MSU test'}]`);
  if (!cfg.mock && (!cfg.merchant || !cfg.user || !cfg.password)) console.warn('WARNING: MSU_MERCHANT / MSU_MERCHANTUSER / MSU_MERCHANTPASSWORD are not set (see .env.example)');
});
