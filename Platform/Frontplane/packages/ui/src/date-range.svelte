<!--
	OP item 1: From and To date pickers for a GET filter form. Checks the rules as the officer picks (messages under the
	field, ADR-059 style); the server checks the same rules again. Values post as yyyy-mm-dd under `from` and `to`.
-->
<script lang="ts">
	import DatePicker from './date-picker.svelte';
	import Label from './label.svelte';
	import { checkRange, type RangeErrors } from './date-range.js';

	let {
		from = $bindable(''),
		to = $bindable(''),
		today,
		future = false,
		errors: serverErrors = {},
		locale = 'en',
		labels
	}: {
		from?: string;
		to?: string;
		today: string;
		/** Days after today can be chosen too. */
		future?: boolean;
		errors?: RangeErrors;
		locale?: string;
		labels: { from: string; to: string; message: (problem: string) => string };
	} = $props();

	let touched = $state(false);
	const errors = $derived(touched ? checkRange(from, to, today, future) : serverErrors);
</script>

<Label>
	{labels.from}
	<span onfocusin={() => (touched = true)} onclick={() => (touched = true)} role="presentation">
		<DatePicker name="from" bind:value={from} max={to && (future || to < today) ? to : future ? undefined : today} {locale} />
	</span>
	{#if errors.from}<span class="text-xs font-normal text-destructive" role="alert">{labels.message(errors.from)}</span>{/if}
</Label>
<Label>
	{labels.to}
	<span onfocusin={() => (touched = true)} onclick={() => (touched = true)} role="presentation">
		<DatePicker name="to" bind:value={to} min={from || undefined} max={future ? undefined : today} {locale} />
	</span>
	{#if errors.to}<span class="text-xs font-normal text-destructive" role="alert">{labels.message(errors.to)}</span>{/if}
</Label>
