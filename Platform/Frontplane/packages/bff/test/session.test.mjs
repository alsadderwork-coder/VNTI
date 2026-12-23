import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { after, before, beforeEach, test } from 'node:test';
import { createApi } from '../src/index.ts';

// An API that, like the real one, ends the session when a refresh token is used twice.
let server, api, refreshes, used, refreshStatus;
before(async () => {
	server = createServer(async (request, response) => {
		let body = '';
		for await (const part of request) body += part;
		const answer = (status, value) => response.writeHead(status, { 'content-type': 'application/json' }).end(JSON.stringify(value));
		if (request.url !== '/refresh') return answer(request.headers.authorization === `Bearer access-${refreshes}` ? 200 : 401, { ok: true });
		const { refreshToken } = JSON.parse(body);
		refreshes++;
		await new Promise((r) => setTimeout(r, 20));
		if (refreshStatus !== 200) return answer(refreshStatus, {});
		if (used.has(refreshToken)) return answer(401, { error: 'refresh token not valid' });
		used.add(refreshToken);
		answer(200, { accessToken: `access-${refreshes}`, refreshToken: `refresh-${refreshes}`, expiresIn: 600 });
	});
	await new Promise((r) => server.listen(0, '127.0.0.1', r));
});
after(() => server.close());
beforeEach(() => {
	[refreshes, used, refreshStatus] = [0, new Set(), 200];
	api = createApi({ baseUrl: `http://127.0.0.1:${server.address().port}`, refreshPath: '/refresh', secureCookies: false });
});

const browser = (values) => {
	const jar = new Map(Object.entries(values));
	return { get: (name) => jar.get(name), set: (name, value) => jar.set(name, value), delete: (name) => jar.delete(name) };
};

test('several calls at once renew an ended access token only once', async () => {
	const cookies = browser({ vnti_rt: 'start' });
	await Promise.all([1, 2, 3, 4].map(() => api.call(cookies, '/data')));
	assert.equal(refreshes, 1);
	assert.equal(cookies.get('vnti_rt'), 'refresh-1');
});

test('a request that still carries the old cookies gets the same new session', async () => {
	await api.call(browser({ vnti_rt: 'start' }), '/data');
	const late = browser({ vnti_rt: 'start' });
	await api.call(late, '/data');
	assert.equal(refreshes, 1);
	assert.equal(late.get('vnti_rt'), 'refresh-1');
});

test('a busy API does not sign the person out, a refused token does', async () => {
	const cookies = browser({ vnti_rt: 'start' });
	refreshStatus = 503;
	await assert.rejects(api.call(cookies, '/data'), { status: 503 });
	assert.equal(cookies.get('vnti_rt'), 'start');
	refreshStatus = 401;
	await assert.rejects(api.call(cookies, '/data'), { status: 401 });
	assert.equal(cookies.get('vnti_rt'), undefined);
});
