import assert from 'node:assert/strict';
import { test } from 'node:test';
import { termsBlocks } from '../src/lib/shared-content.ts';
import { renewalOpens } from '../src/lib/applications.ts';
import { sortTrips, staysUntil } from '../src/lib/trips.ts';

test('a trip is upcoming until its day of arrival is over, or it is cancelled', () => {
	const trip = (arrivalDate, status = 'clear') => ({ arrivalDate, status });
	const { upcoming, past } = sortTrips([trip('2027-03-10'), trip('2027-03-01'), trip('2027-02-20'), trip('2027-03-04', 'cancelled'), trip('2027-02-28')], '2027-03-01');
	assert.deepEqual(upcoming.map((t) => t.arrivalDate), ['2027-03-01', '2027-03-10']);
	assert.deepEqual(past.map((t) => t.arrivalDate), ['2027-03-04', '2027-02-28', '2027-02-20']);
	assert.equal(staysUntil({ arrivalDate: '2027-02-27', stayDays: 3 }), '2027-03-02');
});

test('the terms are read as headings and paragraphs', () => {
	assert.deepEqual(termsBlocks('## Fees\n One\r\ntwo\n\n\nThree\n## Data\nFour\n').map((b) => [b.heading, b.text]), [[true, 'Fees'], [false, 'One\ntwo'], [false, 'Three'], [true, 'Data'], [false, 'Four']]);
});

test('the page says when the first renewal opens, only when nothing can be renewed yet', () => {
	const now = Date.parse('2027-01-01T00:00:00Z');
	const line = (id, validUntil) => ({ id, destination: id, status: 'Granted', role: 'Destination', renewsDraftId: null, validUntil });
	assert.equal(renewalOpens({ open: true, applications: [line('JM', '2027-12-01T00:00:00Z'), line('TT', '2027-06-01T00:00:00Z')] }, now), '2027-03-03T00:00:00.000Z');
	assert.equal(renewalOpens({ open: true, applications: [line('JM', '2027-02-01T00:00:00Z')] }, now), null);
	assert.equal(renewalOpens({ open: false, applications: [line('JM', '2027-12-01T00:00:00Z')] }, now), null);
});
