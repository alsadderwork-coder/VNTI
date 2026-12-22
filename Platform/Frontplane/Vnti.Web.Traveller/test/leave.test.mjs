import assert from 'node:assert/strict';
import { test } from 'node:test';
import { isRedirect, redirect } from '@sveltejs/kit';
import { leaveTo } from '../src/lib/server/leave.ts';

const thrown = (run) => {
	try {
		run();
	} catch (error) {
		return error;
	}
	assert.fail('expected a redirect or an error');
};

test('leaves for the payment or capture page of another origin', () => {
	const result = thrown(() => leaveTo('http://localhost:5300/pay/chk_1?return=http%3A%2F%2Flocalhost%3A3010%2Ftrips'));
	assert.ok(isRedirect(result));
	assert.equal(result.status, 303);
	assert.equal(String(result.location), 'http://localhost:5300/pay/chk_1?return=http%3A%2F%2Flocalhost%3A3010%2Ftrips');
});

test('SvelteKit refuses the same address without the allowance (the cause of the 500)', () => {
	assert.ok(!isRedirect(thrown(() => redirect(303, 'http://localhost:5300/pay/chk_1'))));
});

test('refuses an address that is not a web page', () => {
	assert.ok(!isRedirect(thrown(() => leaveTo('javascript:alert(1)'))));
	assert.ok(!isRedirect(thrown(() => leaveTo('/applications'))));
});
