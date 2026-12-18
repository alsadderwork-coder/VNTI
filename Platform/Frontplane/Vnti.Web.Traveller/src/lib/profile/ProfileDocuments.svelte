<!--
	ADR-063 (walkthrough item 17): the documents of the profile, collected once by type. Each type lists the countries
	asking for it; it is required only for the countries the traveller chose. Each chosen country gets its own copy of
	the file when the application is submitted (ADR-051 decision 6).
-->
<script lang="ts">
	import { toast } from 'svelte-sonner';
	import { Paperclip, Trash2, Upload, Info } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { text } from '#lib/services.js';
	import type { TravellerAttachment } from '#lib/types.js';
	import type { DocumentType } from './documents.js';

	let {
		types,
		uploads = $bindable(),
		chosen = [],
		locale,
		t,
		country
	}: {
		types: DocumentType[];
		uploads: TravellerAttachment[];
		/** The countries the traveller chose; a type is required when one of them requires it. */
		chosen?: string[];
		locale: string;
		t: (key: string, values?: Record<string, string | number>) => string;
		country: (code: string) => string;
	} = $props();

	let busy = $state<Record<string, boolean>>({});
	const held = (code: string) => uploads.find((u) => u.destination === '*' && u.requirementCode === code);
	const requiredFor = (d: DocumentType) => d.requiredBy.filter((c) => chosen.includes(c));
	const names = (types: string[]) => types.map((m) => (m === 'application/pdf' ? 'PDF' : m === 'image/png' ? 'PNG' : 'JPEG')).join(', ');

	function base64(file: File) {
		return new Promise<string>((resolve, reject) => {
			const reader = new FileReader();
			reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
			reader.onerror = () => reject(reader.error);
			reader.readAsDataURL(file);
		});
	}

	async function upload(d: DocumentType, input: HTMLInputElement) {
		const file = input.files?.[0];
		input.value = '';
		if (!file) return;
		if (!d.mediaTypes.includes(file.type)) return toast.error(t('apply.docs.wrongType', { types: names(d.mediaTypes) }));
		if (file.size > d.maxSizeKb * 1024) return toast.error(t('apply.docs.tooBig', { size: d.maxSizeKb }));
		busy[d.code] = true;
		try {
			const response = await fetch('/apply/attachments', {
				method: 'POST',
				headers: { 'content-type': 'application/json' },
				body: JSON.stringify({ destination: '*', productCode: '*', requirementCode: d.code, fileName: file.name, mediaType: file.type, contentBase64: await base64(file) })
			});
			const result = await response.json();
			if (!response.ok) throw new Error(result.error ?? response.statusText);
			uploads = [...uploads.filter((u) => !(u.destination === '*' && u.requirementCode === d.code)), result as TravellerAttachment];
			toast.success(t('apply.docs.uploaded', { name: file.name }));
		} catch (e) {
			toast.error(e instanceof Error ? e.message : String(e));
		} finally {
			busy[d.code] = false;
		}
	}

	async function remove(u: TravellerAttachment) {
		const response = await fetch(`/apply/attachments?id=${u.id}`, { method: 'DELETE' });
		if (response.ok) uploads = uploads.filter((x) => x.id !== u.id);
		else toast.error((await response.json().catch(() => ({}))).error ?? response.statusText);
	}
</script>

<div class="grid gap-2 text-sm">
	{#each types as d (d.code)}
		{@const u = held(d.code)}
		{@const needed = requiredFor(d)}
		<div class="flex flex-wrap items-center gap-2 rounded-lg border bg-muted/40 p-3" class:border-warning={needed.length > 0 && !u}>
			<Paperclip class="size-4 shrink-0 text-muted-foreground" />
			<div class="min-w-48 flex-1">
				<div>
					{text(d.requirement.label, locale, d.defaultLanguage) || d.code}
					{#if needed.length}<Badge variant="warning">{t('profile.docs.requiredFor', { countries: needed.map(country).join(', ') })}</Badge>{:else}<Badge variant="secondary">{t('svc.optional')}</Badge>{/if}
				</div>
				<div class="text-xs text-muted-foreground">{t('profile.docs.askedBy', { countries: d.countries.map(country).join(', ') })} · {t('svc.fileRule', { types: names(d.mediaTypes), size: Math.round((d.maxSizeKb / 1024) * 10) / 10 })}</div>
			</div>
			{#if u}
				<span class="max-w-48 truncate text-xs" dir="auto" title={u.fileName}>{u.fileName}</span>
				<Button type="button" size="sm" variant="ghost" onclick={() => remove(u)} aria-label={t('apply.docs.remove')}><Trash2 class="size-4" /></Button>
			{/if}
			<label class="inline-flex min-h-10 cursor-pointer items-center justify-center gap-1.5 rounded-lg border border-primary/40 bg-card px-3 text-[0.8125rem] font-medium text-primary focus-within:ring-[3px] focus-within:ring-ring/50 hover:bg-primary/5 max-sm:w-full md:min-h-8" class:opacity-50={busy[d.code]}>
				<Upload class="size-3.5" />{busy[d.code] ? t('apply.docs.uploading') : u ? t('apply.docs.replace') : t('apply.docs.choose')}
				<input type="file" class="sr-only" accept={d.mediaTypes.join(',')} disabled={busy[d.code]} onchange={(e) => upload(d, e.currentTarget)} />
			</label>
		</div>
	{:else}
		<p class="text-muted-foreground">{t('profile.files.none')}</p>
	{/each}
	<p class="flex items-start gap-1.5 text-xs text-muted-foreground"><Info class="mt-0.5 size-3.5 shrink-0" />{t('profile.docs.privacy')}</p>
</div>
