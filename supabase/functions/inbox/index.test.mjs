/**
 * The inbox function, run for real against a stand-in database:
 * `node --test supabase/functions/inbox/index.test.mjs`. The deployed file is
 * imported as it is: `Deno.serve` is caught to get the handler, `Deno.env`
 * supplies a fake project, and `fetch` answers the PostgREST calls from
 * memory. No network, no deployment. Node 22.18 or newer strips the types by
 * itself.
 *
 * What it pins: each token opens only its own app and its own role, an
 * envelope is stored only with the right magic and size, a drain sees only
 * its own app's envelopes, an ack cannot touch another app's rows, and the
 * failed / done / retry states move as the PC's drain expects.
 */
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { after, before, beforeEach, describe, test } from 'node:test';

const TOKENS = {
  'screen-time': { upload: 'st-upload-token-0123456789', drain: 'st-drain-token-0123456789' },
  'data-usage': { upload: 'du-upload-token-0123456789', drain: 'du-drain-token-0123456789' },
};
const st = TOKENS['screen-time'];
const du = TOKENS['data-usage'];
const sha = (s) => createHash('sha256').update(s).digest('hex');
const keys = Object.entries(TOKENS).flatMap(([app, roles]) =>
  Object.entries(roles).map(([role, token]) => ({ app, role, token_sha256: sha(token) })));

const tables = { inbox_keys: keys, inbox_envelopes: [] };
let nextId = 1;
const writes = [];
const seenKeys = new Set();
const realFetch = globalThis.fetch;
let handler;

/** The PostgREST filters the function uses, and no others. */
function matches(row, params) {
  for (const [k, v] of params) {
    if (['select', 'order', 'limit'].includes(k)) continue;
    const [op, ...rest] = v.split('.');
    const arg = rest.join('.');
    const val = row[k];
    if (op === 'eq' && String(val) !== arg) return false;
    if (op === 'is' && arg === 'null' && val != null) return false;
    if (op === 'gt' && !(Number(val) > Number(arg))) return false;
    if (op === 'in' && !arg.slice(1, -1).split(',').includes(String(val))) return false;
  }
  return true;
}

before(async () => {
  globalThis.Deno = {
    env: { get: (k) => ({ SUPABASE_URL: 'https://project.invalid', SUPABASE_SERVICE_ROLE_KEY: 'service-key' })[k] },
    serve: (h) => { handler = h; },
  };
  globalThis.fetch = async (input, init = {}) => {
    const url = new URL(String(input));
    const table = url.pathname.split('/').pop();
    const rows = tables[table];
    if (!url.href.startsWith('https://project.invalid/rest/v1/') || !rows) return new Response('no', { status: 404 });
    seenKeys.add(init.headers?.apikey);
    const method = init.method ?? 'GET';
    const hit = rows.filter((r) => matches(r, url.searchParams));
    if (method === 'GET') {
      const limit = Number(url.searchParams.get('limit')) || hit.length;
      return Response.json(hit.sort((a, b) => a.id - b.id).slice(0, limit));
    }
    if (method === 'HEAD') return new Response(null, { headers: { 'content-range': `0-${hit.length}/${hit.length}` } });
    writes.push(method);
    if (method === 'POST') {
      const row = { ...JSON.parse(init.body), id: nextId++, received_at: new Date().toISOString(), failed_at: null, error: null };
      rows.push(row);
      return Response.json([row], { status: 201 });
    }
    if (method === 'DELETE') tables[table] = rows.filter((r) => !hit.includes(r));
    if (method === 'PATCH') for (const r of hit) Object.assign(r, JSON.parse(init.body));
    return new Response(null, { status: 204 });
  };
  await import('./index.ts');
});
after(() => { globalThis.fetch = realFetch; delete globalThis.Deno; });

async function call(path, token, init = {}) {
  const headers = new Headers(init.headers);
  if (token) headers.set('authorization', `Bearer ${token}`);
  const res = await handler(new Request(`https://project.invalid/functions/v1/inbox${path}`, { ...init, headers }));
  return { status: res.status, body: await res.json() };
}
const envelope = (magic, size = 4 + 65 + 12 + 16 + 10) => {
  const b = new Uint8Array(size);
  b.set([...magic].map((c) => c.charCodeAt(0)));
  return b;
};
const post = (body, token = st.upload, headers = {}) => call('/screen-time', token, { method: 'POST', body, headers });
const ack = (token, body, app = 'screen-time') => call(`/${app}/ack`, token, { method: 'POST', body: JSON.stringify(body) });
const pending = async (query = '') => (await call(`/screen-time/pending${query}`, st.drain)).body;
const ids = (b) => b.envelopes.map((e) => e.id);

/** An empty inbox per test, then as many of this app's envelopes as asked for. */
async function fill(n) {
  const made = [];
  for (let i = 0; i < n; i++) made.push((await post(envelope('STI1'))).body.id);
  writes.length = 0;
  return made;
}
beforeEach(() => { tables.inbox_envelopes = []; writes.length = 0; });

describe('routing and tokens', () => {
  test('an unknown path is 404, and no token is 401', async () => {
    assert.equal((await call('/screen-time/nope', st.upload)).status, 404);
    assert.equal((await call('/screen-time', null)).status, 401);
  });
  test('an upload token answers its own app only', async () => {
    assert.deepEqual((await call('/screen-time', st.upload)).body, { ok: true, inbox: true });
    assert.equal((await call('/screen-time', du.upload)).status, 401);
    assert.equal((await call('', du.upload)).status, 200, 'no app segment means data-usage');
  });
  test('each token has one role', async () => {
    assert.equal((await call('/screen-time', st.drain)).status, 401);
    assert.equal((await call('/screen-time/pending', st.upload)).status, 401);
    assert.equal((await call('/screen-time/pending', du.drain)).status, 401);
    assert.equal((await call('/screen-time/pending', st.drain, { method: 'POST' })).status, 405);
  });
});

describe('storing', () => {
  test('only an envelope of this app is stored', async () => {
    assert.equal((await post('{"device":{}}')).status, 400);
    assert.equal((await post(envelope('DUI1'))).status, 400);
    assert.equal((await post(envelope('STI1', 20))).status, 400);
    assert.deepEqual(writes, []);
  });
  test('an oversize body is refused, declared or not', async () => {
    assert.equal((await post(envelope('STI1'), st.upload, { 'content-length': String(9 * 1024 * 1024) })).status, 413);
    const chunks = new ReadableStream({
      start(c) { for (let i = 0; i < 9; i++) c.enqueue(envelope('STI1', 1024 * 1024)); c.close(); },
    });
    assert.equal((await call('/screen-time', st.upload, { method: 'POST', body: chunks, duplex: 'half' })).status, 413);
    assert.deepEqual(writes, []);
  });
  test('a stored row keeps its app and hint', async () => {
    const r = await post(envelope('STI1'), st.upload, { 'x-device-hint': 'phone-a' });
    assert.deepEqual([r.status, r.body.ok, typeof r.body.id], [200, true, 'number']);
    assert.deepEqual(tables.inbox_envelopes.map((e) => [e.app, e.device_hint]), [['screen-time', 'phone-a']]);
  });
});

describe('draining', () => {
  test('a drain sees only its own app, in order, by page', async () => {
    const [a, b, c] = await fill(3);
    await call('', du.upload, { method: 'POST', body: envelope('DUI1') });
    const page = await pending();
    assert.deepEqual([ids(page), page.remaining], [[a, b, c], 3]);
    assert.deepEqual(ids(await pending(`?after=${a}&limit=1`)), [b]);
  });
  test("an ack for another app's id deletes nothing", async () => {
    const [a] = await fill(1);
    await ack(du.drain, { done: [a] }, 'data-usage');
    assert.deepEqual(ids(await pending()), [a]);
    assert.equal((await ack(du.drain, { done: [a] })).status, 401);
  });
  test('an oversized ack changes nothing, by ids or by bytes', async () => {
    const [a] = await fill(1);
    assert.equal((await ack(st.drain, { done: Array.from({ length: 101 }, (_, i) => i + 1) })).status, 413);
    const chunks = new ReadableStream({
      start(c) { for (let i = 0; i < 16; i++) c.enqueue(new Uint8Array(64 * 1024)); c.close(); },
    });
    assert.equal((await call('/screen-time/ack', st.drain, { method: 'POST', body: chunks, duplex: 'half' })).status, 413);
    assert.deepEqual(writes, []);
    assert.deepEqual(ids(await pending()), [a]);
  });
  test('done goes, failed is set aside, and a retry sees it with its error', async () => {
    const [a, b, c] = await fill(3);
    const r = await ack(st.drain, { done: [a, 'x', -1, 1.5, 0, 1e300], failed: [{ id: b, error: 'bad payload' }] });
    assert.deepEqual(r.body, { ok: true, deleted: 1, failed: 1 });
    assert.deepEqual(ids(await pending()), [c]);
    const retry = await pending('?failed=1');
    assert.deepEqual([ids(retry), retry.envelopes[0].error], [[b, c], 'bad payload']);
  });
  test('a junk ack body is an empty ack', async () => {
    assert.deepEqual((await call('/screen-time/ack', st.drain, { method: 'POST', body: 'not json' })).body, { ok: true, deleted: 0, failed: 0 });
    assert.deepEqual([...seenKeys], ['service-key'], 'every database call carried the service key');
  });
});
