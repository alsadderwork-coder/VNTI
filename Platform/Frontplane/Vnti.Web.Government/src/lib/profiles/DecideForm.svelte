<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	/** One audited decision on a citizen profile case: a choice and a note (ADR-052). */
	let { id, options, noteName = 'note', noteLabel, noteOptionalFor = [] }: { id: string; options: [string, string][]; noteName?: string; noteLabel: string; /** Decisions that need no note. */ noteOptionalFor?: string[] } = $props();
	const { t } = $derived(i18n(page.data.locale));
	let decision = $derived(options[0][0]);
</script>

<form method="POST" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)_auto]">
	<input type="hidden" name="id" value={id} />
	<Label>{t('prof.decision')}<Select name="decision" bind:value={decision}>{#each options as [value, text] (value)}<option {value}>{text}</option>{/each}</Select></Label>
	<Label>{noteLabel}<Input name={noteName} required={!noteOptionalFor.includes(decision)} maxlength={1000} /></Label>
	<Button type="submit">{t('prof.record')}</Button>
</form>
