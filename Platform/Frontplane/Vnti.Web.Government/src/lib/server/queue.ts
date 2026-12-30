import type { Cookies } from '@sveltejs/kit';

/**
 * The table of cases (own citizens or foreign applicants) as the officer left it: its filters, sorting and page, for the way back from a case. A session
 * cookie that holds only the query of that one page, so it cannot lead anywhere else.
 */
const NAME = 'vnti_queue';
const KIND = 'kind';

export function rememberQueue(cookies: Cookies, url: URL) {
	const query = new URLSearchParams(url.searchParams);
	query.delete(KIND);
	if (url.pathname === '/citizens') query.set(KIND, 'citizens');
	query.delete('done');
	const value = query.toString();
	if (value.length > 1500) return;
	cookies.set(NAME, value, { path: '/', httpOnly: true, sameSite: 'lax', secure: url.protocol === 'https:' });
}

/** Back to the table; `done` is a message key the layout shows as a notice. */
export function queueUrl(cookies: Cookies, done?: string): string {
	const query = new URLSearchParams(cookies.get(NAME) ?? '');
	const base = query.get(KIND) === 'citizens' ? '/citizens' : '/applications';
	query.delete(KIND);
	if (done) query.set('done', done);
	const text = query.toString();
	return text ? `${base}?${text}` : base;
}
