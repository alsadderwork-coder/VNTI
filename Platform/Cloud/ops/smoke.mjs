#!/usr/bin/env node
// Smoke test for the running local stack (docker compose, development/local-stack.md). Node 22, no dependencies.
// Checks every service of every country in VNTI_COUNTRIES, then runs one synthetic traveller end to end:
// register at the first country's home service, verify the e-mail, complete the profile, apply to the second
// country, pay at the payment simulator, and have that country's officer grant the case.
//   node Platform/Cloud/ops/smoke.mjs                 (JM, TT, BB, JO: the default stack, ADR-062)
//   VNTI_COUNTRIES=JM,TT,BB,GY,BS,HT,SR,BZ,JO node Platform/Cloud/ops/smoke.mjs   (with --profile caribbean-all)
// Hosted demo (deployment/hostinger.md): VNTI_SMOKE_DOMAIN=<domain> uses https://<service>-<country>.<domain>; with the
// demo gate on, VNTI_SMOKE_AUTH=user:password is sent to the portals, consoles and simulators. VNTI_SECRETS points at
// a copy of the server's secrets folder (the test reads the demo users from it).
// Exit code 0 when everything passed. Synthetic data only; never point this at a real deployment.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const secrets = process.env.VNTI_SECRETS ?? join(dirname(fileURLToPath(import.meta.url)), '..', 'secrets');
const host = process.env.VNTI_SMOKE_HOST ?? 'localhost';
const domain = process.env.VNTI_SMOKE_DOMAIN;
const gate = process.env.VNTI_SMOKE_AUTH ? `Basic ${Buffer.from(process.env.VNTI_SMOKE_AUTH).toString('base64')}` : null;
const countries = (process.env.VNTI_COUNTRIES ?? 'JM,TT,BB,JO').split(',').map((c) => c.trim().toUpperCase()).filter(Boolean);

// Port plan of docker-compose.yml, in the order of Vnti.Admin/DevSetup/DemoCountries.cs.
const order = ['JM', 'TT', 'BB', 'GY', 'BS', 'HT', 'SR', 'BZ', 'JO', 'KE', 'RW', 'UG', 'GH', 'NG', 'SN', 'CI', 'AO', 'ZM', 'ZA'];
const travellerPorts = [3000, 3003, 3004, 3005, 3006, 3007, 3008, 3009, 3010, 3101, 3102, 3103, 3104, 3105, 3106, 3107, 3108, 3109, 3110];
const governmentPorts = [3001, 3002, 3011, 3012, 3013, 3014, 3015, 3016, 3017, 3111, 3112, 3113, 3114, 3115, 3116, 3117, 3118, 3119, 3120];
const ports = (cc) => {
	const i = order.indexOf(cc);
	if (i < 0) throw new Error(`Unknown demo country ${cc}`);
	return { home: i < 9 ? 5101 + i : 5112 + i, node: i < 9 ? 5201 + i : 5212 + i, nodeIntegration: i < 9 ? 5211 + i : 5222 + i, traveller: travellerPorts[i], government: governmentPorts[i] };
};
// Base URL of each service of a country: published ports locally, subdomains when hosted.
const urls = (cc) => {
	if (domain) {
		const c = cc.toLowerCase();
		return { home: `https://home-${c}.${domain}`, node: `https://node-${c}.${domain}`, traveller: `https://travel-${c}.${domain}`, government: `https://gov-${c}.${domain}` };
	}
	const p = ports(cc);
	return { home: `http://${host}:${p.home}`, node: `http://${host}:${p.node}`, nodeIntegration: `http://${host}:${p.nodeIntegration}`, traveller: `http://${host}:${p.traveller}`, government: `http://${host}:${p.government}` };
};
const gated = (url) => gate && domain && /^https:\/\/(sim|travel-|gov-)/.test(url);
const products = { JM: 'JM-PRECLEARANCE', TT: 'TT-PRECLEARANCE' };
const nationalities = { JM: 'JAM', TT: 'TTO', BB: 'BRB', GY: 'GUY', BS: 'BHS', HT: 'HTI', SR: 'SUR', BZ: 'BLZ', JO: 'JOR' };
const simulators = domain ? `https://sim.${domain}` : `http://${host}:5300`;

let failures = 0;
let chain = true; // end-to-end steps run only while the previous step passed
async function check(name, fn, { step = false } = {}) {
	if (step && !chain) return console.log(`skip ${name}`);
	const started = Date.now();
	try {
		const detail = await fn();
		const note = typeof detail === 'string' && detail.length < 80 ? ` (${detail})` : '';
		console.log(`ok   ${name}${note} ${Date.now() - started} ms`);
	} catch (error) {
		failures++;
		if (step) chain = false;
		console.log(`FAIL ${name}: ${error.message}`);
	}
}

async function call(url, { method = 'GET', body, token, expect = [200] } = {}) {
	const response = await fetch(url, {
		method,
		headers: { ...(body ? { 'content-type': 'application/json' } : {}), ...(token ? { authorization: `Bearer ${token}` } : gated(url) ? { authorization: gate } : {}) },
		body: body ? JSON.stringify(body) : undefined,
		redirect: 'manual'
	});
	const text = await response.text();
	if (!expect.includes(response.status)) throw new Error(`${method} ${url} returned ${response.status}: ${text.slice(0, 200)}`);
	try {
		return text ? JSON.parse(text) : null;
	} catch {
		return text;
	}
}

async function waitFor(what, probe, done, seconds = 60) {
	const until = Date.now() + seconds * 1000;
	let last;
	while (Date.now() < until) {
		last = await probe();
		if (done(last)) return last;
		await new Promise((r) => setTimeout(r, 1000));
	}
	throw new Error(`timed out waiting for ${what}; last value: ${JSON.stringify(last)?.slice(0, 300)}`);
}

const testUsers = (file) => JSON.parse(readFileSync(join(secrets, file), 'utf8'));
const signIn = async (base, email, password) => (await call(`${base}/auth/v1/login`, { method: 'POST', body: { email, password } })).accessToken;

// 1. Every service answers.
await check('simulators /health', () => call(`${simulators}/health`));
for (const cc of countries) {
	const u = urls(cc);
	await check(`home ${cc} /health`, () => call(`${u.home}/health`));
	await check(`node ${cc} /health`, () => call(`${u.node}/health`));
	// ADR-044: the member list lives on the integration host, published locally only (the hosted demo keeps it internal).
	if (u.nodeIntegration) await check(`node ${cc} member list covers ${countries.length} countries`, async () => {
		const members = await call(`${u.nodeIntegration}/federation/v1/members/status`);
		const count = Array.isArray(members) ? members.length : (members.members ?? members.entries ?? []).length;
		if (count < countries.length) throw new Error(`${count} members: ${JSON.stringify(members).slice(0, 200)}`);
		return `${count}`;
	});
	await check(`traveller portal ${cc} sign-in page`, () => call(`${u.traveller}/login`));
	await check(`government portal ${cc} sign-in page`, () => call(`${u.government}/login`));
	await check(`government portal ${cc} potential countries`, () => call(`${u.government}/potential-countries`));
	await check(`officer sign-in at node ${cc}`, async () => {
		const officer = testUsers(`test-users-${cc.toLowerCase()}.json`).find((u) => u.role === 'officer');
		if (!officer) throw new Error('no officer test user');
		await signIn(u.node, officer.email, officer.password);
	});
	// ADR-052: one staff account per country; the home service accepts the node's token for citizen profile work.
	await check(`citizen profile reviewer of ${cc} reads the home duplicate queue`, async () => {
		const reviewer = testUsers(`test-users-${cc.toLowerCase()}.json`).find((u) => u.role === 'profile-reviewer');
		if (!reviewer) throw new Error('no profile reviewer test user');
		const token = await signIn(u.node, reviewer.email, reviewer.password);
		await call(`${u.home}/api/platform/duplicates`, { token });
	});
}

// 2. One traveller end to end: home = first country, destination = second (both need a visit product).
const [homeCc, destinationCc] = countries.filter((c) => products[c]);
if (homeCc && destinationCc) {
	const home = urls(homeCc).home;
	const node = urls(destinationCc).node;
	const run = `${Date.now().toString(36)}${Math.floor(Math.random() * 1e4)}`;
	const email = `smoke-${run}@travellers.vnti.test`;
	const password = `Smoke-${run}-Pass!`;
	const surname = `SMOKE${run}`.toUpperCase().slice(0, 20);
	let token;

	await check(`traveller registers at home ${homeCc}`, async () => {
		await call(`${home}/auth/v1/register`, { method: 'POST', body: { email, password, displayName: 'Smoke traveller' }, expect: [200, 201, 202, 204] });
		const mail = await waitFor('verification e-mail', () => call(`${simulators}/notifications/v1/messages?to=${encodeURIComponent(email)}`), (m) => m.length > 0);
		const code = mail[0].body.split(' ').find((w) => w.length === 7 && w.endsWith('.')).slice(0, -1);
		await call(`${home}/auth/v1/verify-email`, { method: 'POST', body: { email, code }, expect: [200, 204] });
		token = await signIn(home, email, password);
	}, { step: true });
	await check('traveller completes the profile (home KYC simulator)', async () => {
		const nationality = nationalities[homeCc];
		await call(`${home}/api/traveller/profile/personal`, { method: 'PUT', token, body: { givenNames: 'Synthetic', surname, dateOfBirth: '1991-03-03', nationality }, expect: [200, 204] });
		await call(`${home}/api/traveller/profile/employer`, { method: 'PUT', token, body: { employer: { organisation: 'Synthetic Trading Co', role: '2', country: nationality, status: 'employed' } }, expect: [200, 204] });
		await call(`${home}/api/traveller/profile/contact`, { method: 'PUT', token, body: { contact: { addressLine1: '1 Sample Street', city: 'Sample City', cityNotListed: true, country: nationality, phone: '+18765550100' } }, expect: [200, 204] });
		await call(`${home}/api/traveller/profile/documents`, { method: 'POST', token, body: { documentType: 'P', issuingCountry: nationality, number: `S${run}`.slice(0, 9).toUpperCase(), expiresOn: '2034-01-01' }, expect: [200, 201, 204] });
		await call(`${home}/api/traveller/profile/verify-identity`, { method: 'POST', token, body: { faceToken: `face-smoke-${run}` }, expect: [200, 201, 202, 204] });
		const profile = await call(`${home}/api/traveller/profile`, { token });
		if (profile.status !== 'Active') throw new Error(`profile status ${profile.status}`);
	}, { step: true });
	await check(`traveller applies to ${destinationCc} and pays`, async () => {
		// The documents the home country's own approval requires (Jordan: a bank statement), as synthetic files.
		const first = await call(`${home}/api/traveller/submissions/first-approval`, { token });
		for (const d of (first.publication?.attachments ?? []).filter((a) => a.required))
			await call(`${home}/api/traveller/attachments`, { method: 'POST', token, body: { destination: '*', productCode: '*', requirementCode: d.code, fileName: `${d.code}.pdf`, mediaType: 'application/pdf', contentBase64: Buffer.from('%PDF-1.4\n% synthetic\n').toString('base64') }, expect: [200, 201] });
		await call(`${home}/api/traveller/submissions`, {
			method: 'POST',
			token,
			body: { consentGiven: true, items: [{ destination: destinationCc, productCode: products[destinationCc], expedited: false, answers: { purpose: 'Tourism', arrivalDate: '2027-05-01', stayDays: '10', funds: '5000' } }] },
			expect: [200, 201, 202]
		});
		const drafts = await waitFor('payment required', () => call(`${home}/api/traveller/applications`, { token }), (d) => d.some((x) => x.status === 'PaymentRequired'));
		const checkout = drafts.find((x) => x.status === 'PaymentRequired').checkoutUrl.split('/').pop();
		await call(`${simulators}/payments/v1/checkouts/${checkout}/complete?outcome=paid`, { method: 'POST', expect: [200, 204] });
		// ADR-049: a member's national is approved by the home country first. Its officer grants the home approval case
		// when the home workflow sends it to review; the application then goes to the destination.
		const waiting = await waitFor('payment taken', () => call(`${home}/api/traveller/applications`, { token }), (d) => d.some((x) => x.destination === destinationCc && x.status !== 'PaymentRequired'));
		if (waiting.some((x) => x.destination === destinationCc && x.status === 'WaitingForApproval')) {
			const homeNode = urls(homeCc).node;
			const homeOfficer = testUsers(`test-users-${homeCc.toLowerCase()}.json`).find((u) => u.role === 'officer');
			const homeToken = await signIn(homeNode, homeOfficer.email, homeOfficer.password);
			const approval = (q) => q.find((c) => JSON.stringify(c).toUpperCase().includes(surname) && String(c.productCode).endsWith('-HOME-APPROVAL'));
			const queue = await waitFor('home approval case', () => call(`${homeNode}/api/countries/${homeCc}/applications`, { token: homeToken }), (q) => !!approval(q) && ['UnderReview', 'Granted'].includes(approval(q).status));
			const homeCase = approval(queue);
			if (homeCase.status === 'UnderReview') {
				await call(`${homeNode}/api/countries/${homeCc}/applications/${homeCase.id}/claim`, { method: 'POST', token: homeToken, expect: [200, 204] });
				await call(`${homeNode}/api/countries/${homeCc}/applications/${homeCase.id}/decision`, { method: 'POST', token: homeToken, body: { outcome: 'Grant', reasonCode: 'criteria-met' }, expect: [200, 204] });
			}
		}
		// A destination that grants clean cases automatically leaves InAssessment within about a second, so this poll may first
		// see Granted. The next check proves from the case history that the payment moved the case into assessment.
		await waitFor('in assessment', () => call(`${home}/api/traveller/applications`, { token }), (d) => d.some((x) => x.destination === destinationCc && ['InAssessment', 'Granted'].includes(x.status)));
	}, { step: true });
	await check(`${destinationCc} grants the case and the traveller sees it at home`, async () => {
		const officer = testUsers(`test-users-${destinationCc.toLowerCase()}.json`).find((u) => u.role === 'officer');
		const officerToken = await signIn(node, officer.email, officer.password);
		// The destination's workflow may auto-grant a clean case (never auto-refuse); otherwise the officer decides.
		const mine = (q) => q.find((c) => JSON.stringify(c).toUpperCase().includes(surname) && ['UnderReview', 'Granted'].includes(c.status));
		const cases = await waitFor('case at the destination', () => call(`${node}/api/countries/${destinationCc}/applications`, { token: officerToken }), (q) => !!mine(q));
		const found = mine(cases);
		const { events, payment } = await call(`${node}/api/countries/${destinationCc}/applications/${found.id}`, { token: officerToken });
		// ADR-049 single payment: when the first approving country collected for every destination, the destination
		// receives the case already paid (no payment of its own, straight from Received into assessment).
		if (payment === null || payment === undefined) {
			if (!events.some((e) => e.from === 'Received' && e.to === 'InAssessment')) throw new Error(`no payment at the destination and the case did not go into assessment: ${JSON.stringify(events).slice(0, 300)}`);
		} else {
			if (payment.status !== 'Paid') throw new Error(`payment status at the destination: ${payment.status}`);
			if (!events.some((e) => e.from === 'AwaitingPayment' && e.to === 'InAssessment')) throw new Error(`the payment did not move the case into assessment: ${JSON.stringify(events).slice(0, 300)}`);
		}
		if (found.status === 'UnderReview') {
			await call(`${node}/api/countries/${destinationCc}/applications/${found.id}/claim`, { method: 'POST', token: officerToken, expect: [200, 204] });
			await call(`${node}/api/countries/${destinationCc}/applications/${found.id}/decision`, { method: 'POST', token: officerToken, body: { outcome: 'Grant', reasonCode: 'criteria-met' }, expect: [200, 204] });
		}
		await waitFor('granted at home', () => call(`${home}/api/traveller/applications`, { token }), (d) => d.some((x) => x.destination === destinationCc && x.status === 'Granted'));
		return found.status === 'Granted' ? 'auto-granted by the workflow' : 'granted by the officer';
	}, { step: true });
	await check('home issues the card and orders the printed card (workflow card step)', async () => {
		const view = await waitFor('card issued', () => call(`${home}/api/traveller/card`, { token }), (c) => !!c.card && c.card.printOrders.length > 0);
		if (!view.card.cardNumber.startsWith(`VNTI-${homeCc}-`)) throw new Error(`card number ${view.card.cardNumber}`);
		return `${view.card.cardNumber}, printed card ${view.card.printOrders[0].status}`;
	}, { step: true });
} else {
	console.log('skip end-to-end: needs two countries with a visit product (JM and TT)');
}

console.log(failures ? `\n${failures} check(s) failed` : '\nAll checks passed');
process.exit(failures ? 1 : 0);
