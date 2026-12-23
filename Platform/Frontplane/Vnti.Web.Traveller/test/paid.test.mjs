import assert from 'node:assert/strict';
import { test } from 'node:test';
import { isConfirming } from '../src/lib/paid.ts';

test('only the checkout the traveller just paid is being confirmed', () => {
	assert.equal(isConfirming('chk_1', 'http://localhost:5300/pay/chk_1'), true);
	assert.equal(isConfirming('chk_1', 'http://localhost:5300/pay/chk_2'), false);
	assert.equal(isConfirming('chk', 'http://localhost:5300/pay/chk_1'), false);
});

test('a cancelled payment or a missing checkout keeps the Pay button', () => {
	assert.equal(isConfirming(null, 'http://localhost:5300/pay/chk_1'), false);
	assert.equal(isConfirming('', 'http://localhost:5300/pay/'), false);
	assert.equal(isConfirming('chk_1', null), false);
	assert.equal(isConfirming('chk_1', 'not an address'), false);
});
