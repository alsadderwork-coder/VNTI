import { AsyncLocalStorage } from 'node:async_hooks';
import type { Cookies } from '@sveltejs/kit';

/**
 * ADR-055: the browser's address for the request being served, so every API call made for it carries
 * X-Forwarded-For. The API trusts the header only from ForwardedHeaders:TrustedNetworks, and checks a staff
 * member's networks against it on every call.
 */
const caller = new AsyncLocalStorage<string>();

/** Runs fn with the browser's address attached to the API calls it makes (use in hooks.server.ts handle). */
export function withClientAddress<T>(address: string | undefined, fn: () => T): T {
	return address ? caller.run(address, fn) : fn();
}

/**
 * Backend-for-frontend session (ADR-020): the portal server signs in against the API, keeps the
 * access and refresh tokens in HttpOnly, SameSite=Lax cookies (Lax so the session survives the return from the payment page), and calls the API on the user's
 * behalf. Browser JavaScript never sees a token. An expired access token is refreshed once.
 */
export interface ApiOptions {
	baseUrl: string;
	refreshPath: string;
	secureCookies: boolean;
	/** ADR-096: the sign-in ends with the browser, unless the person chose "Remember me" (30 days since the last use). */
	remember?: boolean;
}

export interface TokenResponse {
	accessToken: string;
	refreshToken: string;
	expiresIn: number;
	account?: { id: string; email: string; displayName: string; role: string; countryCode?: string | null; permissions?: string[] };
}

export class ApiError extends Error {
	readonly status: number;
	readonly code?: string;

	constructor(status: number, message: string, code?: string) {
		super(message);
		this.status = status;
		this.code = code;
	}
}

const ACCESS = 'vnti_at';
const REFRESH = 'vnti_rt';
const ACCOUNT = 'vnti_who';
const KEEP = 'vnti_keep';
const KEPT_FOR = 30 * 24 * 3600;
const RENEWAL_KEPT_MS = 30_000;

export function createApi(options: ApiOptions) {
	const cookieOptions = (maxAge?: number) => ({ path: '/', httpOnly: true, sameSite: 'lax' as const, secure: options.secureCookies, maxAge });

	/** `remember` is given at sign-in only; a renewal keeps what was chosen then. */
	function store(cookies: Cookies, tokens: TokenResponse, remember = cookies.get(KEEP) === '1') {
		const lasting = cookieOptions(!options.remember ? 12 * 3600 : remember ? KEPT_FOR : undefined);
		if (options.remember && remember) cookies.set(KEEP, '1', lasting);
		else cookies.delete(KEEP, { path: '/' });
		cookies.set(ACCESS, tokens.accessToken, cookieOptions(tokens.expiresIn));
		cookies.set(REFRESH, tokens.refreshToken, lasting);
		if (tokens.account) {
			cookies.set(ACCOUNT, Buffer.from(JSON.stringify(tokens.account)).toString('base64url'), lasting);
		}
	}

	function clear(cookies: Cookies) {
		for (const name of [ACCESS, REFRESH, ACCOUNT, KEEP]) cookies.delete(name, { path: '/' });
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
		const address = caller.getStore();
		if (address && !headers.has('x-forwarded-for')) headers.set('x-forwarded-for', address);
		if (init.body && !headers.has('content-type')) headers.set('content-type', 'application/json');
		return fetch(new URL(path, options.baseUrl), { ...init, headers });
	}

	/**
	 * A refresh token works once: using it again ends the session, as it could be stolen. A page makes several API calls
	 * at once, and the browser may send another request before it has the new cookies, so calls with the same token share
	 * one renewal, and its result is kept for a short while. Null when the API refused the token.
	 */
	const renewals = new Map<string, Promise<TokenResponse | null>>();

	function renew(refreshToken: string): Promise<TokenResponse | null> {
		const running = renewals.get(refreshToken);
		if (running) return running;
		const renewal = (async () => {
			const response = await raw(options.refreshPath, { method: 'POST', body: JSON.stringify({ refreshToken }) });
			if (response.status === 401 || response.status === 403) return null;
			// A busy or restarting API is not a reason to sign the person out.
			if (!response.ok) throw new ApiError(response.status, response.statusText);
			return (await response.json()) as TokenResponse;
		})();
		renewals.set(refreshToken, renewal);
		renewal.then(
			() => setTimeout(() => renewals.delete(refreshToken), RENEWAL_KEPT_MS).unref(),
			() => renewals.delete(refreshToken)
		);
		return renewal;
	}

	async function refresh(cookies: Cookies): Promise<string | null> {
		const refreshToken = cookies.get(REFRESH);
		if (!refreshToken) return null;
		const tokens = await renew(refreshToken);
		if (!tokens) {
			clear(cookies);
			return null;
		}
		store(cookies, tokens);
		return tokens.accessToken;
	}

	/** Calls the API as the signed-in user. Throws ApiError with the API's problem detail on failure. */
	async function call<T = unknown>(cookies: Cookies, path: string, init: RequestInit = {}): Promise<T> {
		const response = await send(cookies, path, init);
		if (response.status === 204 || response.status === 202) return undefined as T;
		const text = await response.text();
		return (text ? JSON.parse(text) : undefined) as T;
	}

	/** A list the API pages with X-Total-Count; the total falls back to the items' count for unpaged APIs. */
	async function paged<T = unknown>(cookies: Cookies, path: string): Promise<{ items: T[]; total: number }> {
		const response = await send(cookies, path, {});
		const text = await response.text();
		const items = (text ? JSON.parse(text) : []) as T[];
		const total = Number(response.headers.get('x-total-count') ?? items.length);
		return { items, total: Number.isFinite(total) ? total : items.length };
	}

	async function send(cookies: Cookies, path: string, init: RequestInit): Promise<Response> {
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
		return response;
	}

	/** Fetches a file as the signed-in user (ADR-040 attachments). Throws ApiError on failure. */
	async function file(cookies: Cookies, path: string): Promise<{ bytes: ArrayBuffer; contentType: string; disposition: string | null }> {
		let token = cookies.get(ACCESS) ?? (await refresh(cookies)) ?? undefined;
		let response = await raw(path, {}, token);
		if (response.status === 401 && token) {
			token = (await refresh(cookies)) ?? undefined;
			if (token) response = await raw(path, {}, token);
		}
		if (!response.ok) {
			let detail = response.statusText;
			try {
				const problem = await response.json();
				detail = problem.detail ?? problem.title ?? detail;
			} catch {
				/* not JSON */
			}
			throw new ApiError(response.status, detail);
		}
		return { bytes: await response.arrayBuffer(), contentType: response.headers.get('content-type') ?? 'application/octet-stream', disposition: response.headers.get('content-disposition') };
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
		if (refreshToken) renewals.delete(refreshToken);
		if (refreshToken) await raw(logoutPath, { method: 'POST', body: JSON.stringify({ refreshToken }) }).catch(() => undefined);
		clear(cookies);
	}

	return { call, paged, file, anonymous, store, clear, account, signOut };
}

const viewable = new Set(['image/jpeg', 'image/png', 'application/pdf']);

/**
 * A stored document for the viewer of this portal (Ahmad 23 December 2026: no download needed to see it). Only
 * pictures and PDF are shown in place; anything else is a download, so an uploaded file never runs as a page. The type
 * is not guessed by the browser, nothing is cached, and only this portal may frame it.
 */
export function documentResponse(file: { bytes: ArrayBuffer; contentType: string; disposition: string | null }, download = false): Response {
	const type = file.contentType.split(';')[0].trim().toLowerCase();
	const attachment = file.disposition?.replace(/^\s*inline/i, 'attachment') ?? 'attachment';
	return new Response(file.bytes, {
		headers: {
			'content-type': viewable.has(type) ? type : 'application/octet-stream',
			'content-disposition': viewable.has(type) && !download ? 'inline' : attachment,
			'cache-control': 'no-store',
			'x-content-type-options': 'nosniff',
			'x-frame-options': 'SAMEORIGIN',
			'content-security-policy': "frame-ancestors 'self'"
		}
	});
}

export function message(error: unknown): string {
	return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

export interface TestUser {
	name: string;
	email: string;
	password: string;
	role: string;
}

/**
 * Test users for the sign-in page (local development only, as AMAN's sign-in page offers them). The list is
 * read from the JSON file named by VNTI_TEST_USERS_FILE, which only the local Docker stack sets (the dev
 * secrets tool writes it with the generated synthetic passwords). Without the variable, or when NODE_ENV is
 * production and VNTI_ALLOW_TEST_USERS is not "true", the list is empty, so a deployment never shows it.
 */
export async function loadTestUsers(env: Record<string, string | undefined>): Promise<TestUser[]> {
	const file = env.VNTI_TEST_USERS_FILE;
	if (!file) return [];
	if (env.NODE_ENV === 'production' && env.VNTI_ALLOW_TEST_USERS !== 'true') return [];
	try {
		const { readFile } = await import('node:fs/promises');
		const users = JSON.parse(await readFile(file, 'utf8')) as TestUser[];
		return Array.isArray(users) ? users.filter((u) => u && typeof u.email === 'string' && typeof u.password === 'string') : [];
	} catch {
		return [];
	}
}
