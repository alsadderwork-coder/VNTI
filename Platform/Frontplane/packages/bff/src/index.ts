import type { Cookies } from '@sveltejs/kit';

/**
 * Backend-for-frontend session (ADR-020): the portal server signs in against the API, keeps the
 * access and refresh tokens in HttpOnly, SameSite=Lax cookies (Lax so the session survives the return from the payment page), and calls the API on the user's
 * behalf. Browser JavaScript never sees a token. An expired access token is refreshed once.
 */
export interface ApiOptions {
	baseUrl: string;
	refreshPath: string;
	secureCookies: boolean;
}

export interface TokenResponse {
	accessToken: string;
	refreshToken: string;
	expiresIn: number;
	account?: { id: string; email: string; displayName: string; role: string; countryCode?: string | null };
}

export class ApiError extends Error {
	constructor(
		public readonly status: number,
		message: string,
		public readonly code?: string
	) {
		super(message);
	}
}

const ACCESS = 'vnti_at';
const REFRESH = 'vnti_rt';
const ACCOUNT = 'vnti_who';

export function createApi(options: ApiOptions) {
	const cookieOptions = (maxAge: number) => ({ path: '/', httpOnly: true, sameSite: 'lax' as const, secure: options.secureCookies, maxAge });

	function store(cookies: Cookies, tokens: TokenResponse) {
		cookies.set(ACCESS, tokens.accessToken, cookieOptions(tokens.expiresIn));
		cookies.set(REFRESH, tokens.refreshToken, cookieOptions(12 * 3600));
		if (tokens.account) {
			cookies.set(ACCOUNT, Buffer.from(JSON.stringify(tokens.account)).toString('base64url'), cookieOptions(12 * 3600));
		}
	}

	function clear(cookies: Cookies) {
		for (const name of [ACCESS, REFRESH, ACCOUNT]) cookies.delete(name, { path: '/' });
	}

	function account(cookies: Cookies): TokenResponse['account'] | null {
		const raw = cookies.get(ACCOUNT);
		if (!raw || !cookies.get(REFRESH)) return null;
		try {
			return JSON.parse(Buffer.from(raw, 'base64url').toString('utf8'));
		} catch {
			return null;
		}
	}

	async function raw(path: string, init: RequestInit = {}, token?: string): Promise<Response> {
		const headers = new Headers(init.headers);
		if (token) headers.set('authorization', `Bearer ${token}`);
		if (init.body && !headers.has('content-type')) headers.set('content-type', 'application/json');
		return fetch(new URL(path, options.baseUrl), { ...init, headers });
	}

	async function refresh(cookies: Cookies): Promise<string | null> {
		const refreshToken = cookies.get(REFRESH);
		if (!refreshToken) return null;
		const response = await raw(options.refreshPath, { method: 'POST', body: JSON.stringify({ refreshToken }) });
		if (!response.ok) {
			clear(cookies);
			return null;
		}
		const tokens = (await response.json()) as TokenResponse;
		store(cookies, tokens);
		return tokens.accessToken;
	}

	/** Calls the API as the signed-in user. Throws ApiError with the API's problem detail on failure. */
	async function call<T = unknown>(cookies: Cookies, path: string, init: RequestInit = {}): Promise<T> {
		let token = cookies.get(ACCESS) ?? (await refresh(cookies)) ?? undefined;
		let response = await raw(path, init, token);
		if (response.status === 401 && token) {
			token = (await refresh(cookies)) ?? undefined;
			if (token) response = await raw(path, init, token);
		}
		if (!response.ok) {
			let message = response.statusText;
			let code: string | undefined;
			try {
				const problem = await response.json();
				message = problem.detail ?? problem.error ?? problem.title ?? message;
				code = problem.code;
			} catch {
				/* not JSON */
			}
			throw new ApiError(response.status, message, code);
		}
		if (response.status === 204 || response.status === 202) return undefined as T;
		const text = await response.text();
		return (text ? JSON.parse(text) : undefined) as T;
	}

	/**
	 * Anonymous call, for sign-in, registration and public data. Pass the browser's address (SvelteKit
	 * getClientAddress) so the API rate-limits per client instead of per portal pod; the API trusts the
	 * header only from networks it is configured to trust (ForwardedHeaders:TrustedNetworks).
	 */
	async function anonymous<T = unknown>(path: string, init: RequestInit = {}, clientAddress?: string): Promise<{ ok: boolean; status: number; body: T }> {
		const headers = new Headers(init.headers);
		if (clientAddress) headers.set('x-forwarded-for', clientAddress);
		const response = await raw(path, { ...init, headers });
		const text = await response.text();
		let body: unknown = undefined;
		try {
			body = text ? JSON.parse(text) : undefined;
		} catch {
			body = text;
		}
		return { ok: response.ok, status: response.status, body: body as T };
	}

	async function signOut(cookies: Cookies, logoutPath: string) {
		const refreshToken = cookies.get(REFRESH);
		if (refreshToken) await raw(logoutPath, { method: 'POST', body: JSON.stringify({ refreshToken }) }).catch(() => undefined);
		clear(cookies);
	}

	return { call, anonymous, store, clear, account, signOut };
}

export function message(error: unknown): string {
	return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}
