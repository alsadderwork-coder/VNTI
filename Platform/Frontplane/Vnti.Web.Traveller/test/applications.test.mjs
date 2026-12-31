import assert from 'node:assert/strict';
import { test } from 'node:test';
import { approvalChanges, countriesOf, inOrder, renewable, waitingOf } from '../src/lib/applications.ts';

const now = Date.parse('2026-12-29T00:00:00Z');
const line = (id, destination, status, more = {}) => ({ id, destination, status, role: 'Destination', checkoutUrl: null, renewsDraftId: null, validUntil: null, informationRequest: null, identityCheckUrl: null, ...more });
const application = (...applications) => ({ open: true, firstApprover: 'JO', applications });

test('the list names what an application waits for, the home approval first', () => {
	const sub = application(line('1', 'JM', 'InformationRequested', { informationRequest: { id: 'r' } }), line('2', 'JO', 'PaymentRequired', { role: 'HomeApproval', checkoutUrl: 'https://pay.test/1' }), line('3', 'TT', 'PaymentRequired'));
	assert.deepEqual(waitingOf(sub, now).map((w) => [w.kind, w.line.destination]), [['payment', 'JO'], ['information', 'JM']]);
	assert.deepEqual(inOrder(sub.applications).map((a) => a.id), ['2', '1', '3']);
	assert.deepEqual(countriesOf(sub), ['JM', 'TT']);
	assert.deepEqual(countriesOf(application(sub.applications[1])), ['JO']);
});

test('a country can be renewed from 90 days before the end, and again after a renewal that came to nothing', () => {
	const soon = line('1', 'JM', 'Granted', { validUntil: '2027-02-01T00:00:00Z' });
	const later = line('2', 'TT', 'Granted', { validUntil: '2027-12-01T00:00:00Z' });
	assert.deepEqual(renewable(application(soon, later), now), [soon]);
	assert.deepEqual(renewable(application(soon, line('3', 'JM', 'InAssessment', { renewsDraftId: '1' })), now), []);
	assert.deepEqual(renewable(application(soon, line('3', 'JM', 'Withdrawn', { renewsDraftId: '1' })), now), [soon]);
	assert.deepEqual(waitingOf(application(soon), now).map((w) => w.kind), ['renew']);
});

test('a suspended, revoked or restored approval is told; an ordinary grant is not', () => {
	const sub = application(line('1', 'JM', 'Granted'), line('2', 'TT', 'Suspended'), line('3', 'BB', 'Granted', { reinstatedAt: '2026-12-28T00:00:00Z' }), line('4', 'GY', 'Revoked'));
	assert.deepEqual(approvalChanges(sub).map((c) => [c.kind, c.line.destination]), [['suspended', 'TT'], ['reinstated', 'BB'], ['revoked', 'GY']]);
});
