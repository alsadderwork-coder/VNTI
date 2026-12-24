import type { Cookies } from '@sveltejs/kit';

/**
 * The applications table as the officer left it: its filters, sorting and page, for the way back from a case. A session
 * cookie that holds only the query of that one page, so it cannot lead anywhere else.
 */
const NAME = 'vnti_queue';

export function rememberQueue(cookies: Cookies, url: URL) {
	const query = new URLSearchParams(url.searchParams);
	query.delete('done');
	const value = query.toString();
	if (value.length > 1500) return;
	cookies.set(NAME, value, { path: '/applications', httpOnly: true, sameSite: 'lax', secure: url.protocol === 'https:' });
}

/** Back to the table; `done` is a message key the layout shows as a notice. */
export function queueUrl(cookies: Cookies, done?: string): string {
	const query = new URLSearchParams(cookies.get(NAME) ?? '');
	if (done) query.set('done', done);
	const text = query.toString();
	return text ? `/applications?${text}` : '/applications';
}
