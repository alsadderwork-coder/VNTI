import { fail, redirect } from '@sveltejs/kit';
import { message } from '@vnti/bff';
import { api, countryPath } from '#lib/server/api.js';
import { onSessionEnd } from '#lib/server/guard.js';
import { requirePermission } from '#lib/server/supervisor.js';
import { P } from '#lib/permissions.js';
import type { LegalBasisView, PackageImportedItem, PackagePreview, ProductVersionView, WorkflowLibraryEntry } from '#lib/types.js';
import { createService } from '#lib/server/new-service.js';
import type { Actions, PageServerLoad } from './$types';

/** Largest package file the import accepts (the node checks its own limits too). */
const MaxPackageBytes = 2 * 1024 * 1024;

export const load: PageServerLoad = async ({ locals, cookies, url }) => {
	const account = requirePermission(locals, P.productsManage);
	const archived = url.searchParams.get('archived') === '1';
	const classification = url.searchParams.get('class') ?? '';
	const query = new URLSearchParams({ includeArchived: String(archived) });
	if (classification) query.set('classification', classification);
	const [products, library, classifications, legalBasis] = await Promise.all([
		api.call<ProductVersionView[]>(cookies, countryPath('/products')),
		api.call<WorkflowLibraryEntry[]>(cookies, countryPath(`/workflow/library/product?${query}`)),
		api.call<string[]>(cookies, countryPath('/workflow/classifications')),
		api.call<LegalBasisView>(cookies, countryPath('/legal-basis')).catch(() => null)
	]).catch(onSessionEnd);
	return { products, library, classifications, archived, classification, legalBlocks: legalBasis?.goLiveProblems ?? [], me: account.id };
};

const post = (cookies: Parameters<typeof api.call>[0], path: string, body?: unknown) =>
	api.call<unknown>(cookies, countryPath(path), { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

const text = (form: FormData, name: string) => String(form.get(name) ?? '').trim();

export const actions: Actions = {
	/** OP item 31: the guided New service form (moved here from the Products page, 21 Dec 2026). */
	create: async ({ request, cookies }) => createService(request, cookies),
	/** A new draft from any version: the designer opens on it. */
	newVersion: async ({ request, cookies }) => {
		const form = await request.formData();
		let id: string;
		try {
			id = ((await post(cookies, `/products/${text(form, 'id')}/new-version`)) as ProductVersionView).id;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/workflows/${id}`);
	},
	/**
	 * OP item 30: a new workflow on a blank canvas. A run starts at the first step, so the blank workflow is one
	 * officer review and the end; the service's other settings come from the version it starts from.
	 */
	blank: async ({ request, cookies }) => {
		const form = await request.formData();
		let id: string;
		try {
			const draft = (await post(cookies, `/products/${text(form, 'id')}/new-version`)) as ProductVersionView;
			const definition = JSON.parse(draft.designJson ?? draft.definitionJson) as Record<string, unknown>;
			definition.workflow = {
				steps: [
					{ id: 'review', type: 'humanTask', name: 'Officer review', role: 'officer', next: 'end' },
					{ id: 'end', type: 'end', name: 'End' }
				]
			};
			definition.nationalityWorkflows = null;
			await api.call(cookies, countryPath(`/products/${draft.id}`), { method: 'PUT', body: JSON.stringify({ name: draft.name, definition }) });
			id = draft.id;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/workflows/${id}`);
	},
	clone: async ({ request, cookies }) => {
		const form = await request.formData();
		let id: string;
		try {
			id = ((await post(cookies, `/products/${text(form, 'id')}/clone`, { code: text(form, 'code'), name: text(form, 'name') || null })) as ProductVersionView).id;
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		redirect(303, `/workflows/${id}`);
	},
	deactivate: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await post(cookies, `/products/by-code/${encodeURIComponent(text(form, 'code'))}/deactivate`, { reason: text(form, 'reason') });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		return { done: 'deactivated' };
	},
	remove: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await api.call(cookies, countryPath(`/products/${encodeURIComponent(text(form, 'id'))}`), { method: 'DELETE' });
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		return { done: 'deleted' };
	},
	activate: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await post(cookies, `/products/by-code/${encodeURIComponent(text(form, 'code'))}/activate`);
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		return { done: 'activated' };
	},
	archive: async ({ request, cookies }) => {
		const form = await request.formData();
		try {
			await post(cookies, `/workflow/library/product/${encodeURIComponent(text(form, 'code'))}/${form.get('restore') ? 'restore' : 'archive'}`);
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		return { done: form.get('restore') ? 'restored' : 'archived' };
	},
	classify: async ({ request, cookies }) => {
		const form = await request.formData();
		const classifications = text(form, 'classifications').split(',').map((c) => c.trim()).filter(Boolean);
		try {
			await api.call(cookies, countryPath(`/workflow/library/product/${encodeURIComponent(text(form, 'code'))}/classifications`), {
				method: 'PUT',
				body: JSON.stringify({ classifications })
			});
		} catch (error) {
			return fail(400, { error: message(error) });
		}
		return { done: 'classified' };
	},
	/** Reads the uploaded package and asks the node what each item would become; nothing is created yet. */
	preview: async ({ request, cookies }) => {
		const form = await request.formData();
		const file = form.get('package');
		if (!(file instanceof File) || file.size === 0) return fail(400, { error: 'Choose a package file.' });
		if (file.size > MaxPackageBytes) return fail(400, { error: 'The package file is too large.' });
		const raw = await file.text();
		let pkg: unknown;
		try {
			pkg = JSON.parse(raw);
		} catch {
			return fail(400, { error: 'The file is not a workflow package.' });
		}
		try {
			const preview = (await post(cookies, '/workflow/packages/preview', pkg)) as PackagePreview;
			return { preview, packageText: JSON.stringify(pkg) };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	},
	import: async ({ request, cookies }) => {
		const form = await request.formData();
		const packageText = String(form.get('packageText') ?? '');
		if (packageText.length > MaxPackageBytes * 2) return fail(400, { error: 'The package file is too large.' });
		const resolutions = form.getAll('item').map((value) => {
			const [kind, code] = String(value).split('|');
			const action = text(form, `action:${kind}|${code}`) || 'skip';
			const newCode = text(form, `newCode:${kind}|${code}`) || null;
			return { kind, code, action, newCode };
		});
		try {
			const imported = (await post(cookies, '/workflow/packages/import', { package: JSON.parse(packageText), resolutions })) as PackageImportedItem[];
			return { imported };
		} catch (error) {
			return fail(400, { error: message(error) });
		}
	}
};
