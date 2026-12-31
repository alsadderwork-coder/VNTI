<!-- ADR-098: the consent in one line; what it covers is on the terms page, whose version goes with the application. -->
<script lang="ts">
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';

	let { locale, version }: { locale: Locale; version: number } = $props();
	const { t } = $derived(i18n(locale));
	// The operator published another text meanwhile: the answer names it, and the box is open again.
	const changed = $derived((page.form as { termsVersion?: number } | null)?.termsVersion);
	let agreed = $state(false);
	$effect(() => {
		if (changed !== undefined) agreed = false;
	});
	const parts = $derived(t('consent.text').split(/\{(terms|data)\}/));
</script>

<input type="hidden" name="termsVersion" value={changed ?? version} />
<label class="flex items-start gap-3 text-sm">
	<input type="checkbox" name="consent" required bind:checked={agreed} class="mt-0.5 size-5 shrink-0" />
	<span>{#each parts as part, i (i)}{#if i % 2}<a class="font-medium text-primary underline underline-offset-4" href="/terms" target="_blank" rel="noopener">{t(`consent.${part}`)}</a>{:else}{part}{/if}{/each}</span>
</label>
