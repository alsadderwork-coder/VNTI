<script lang="ts">
	import type { Snippet } from 'svelte';
	import { enhance } from './enhance.js';
	import Alert from './alert.svelte';
	import Button, { type ButtonVariant } from './button.svelte';
	import Dialog from './dialog.svelte';

	/**
	 * An action on one record (ADR-046): the fields in a dialog, not squeezed into a table row. Posts to a form
	 * action. It closes when the action succeeds; a refusal stays open and says why.
	 */
	let {
		open = $bindable(false),
		title,
		description,
		action,
		hidden = {},
		submitLabel,
		cancelLabel,
		closeLabel,
		variant = 'default',
		enctype,
		reset = true,
		class: className,
		children
	}: {
		open?: boolean;
		title: string;
		description?: string;
		action: string;
		hidden?: Record<string, string | number | null | undefined>;
		submitLabel: string;
		cancelLabel: string;
		closeLabel?: string;
		variant?: ButtonVariant;
		enctype?: 'multipart/form-data';
		reset?: boolean;
		class?: string;
		children?: Snippet;
	} = $props();

	let refused = $state('');
	let busy = $state(false);
	let notice = $state<HTMLElement | null>(null);
	$effect(() => {
		if (!open) refused = '';
	});
	// The submit button of a long form is far below the message.
	$effect(() => {
		if (refused) notice?.scrollIntoView({ block: 'center' });
	});
</script>

<Dialog bind:open {title} {description} closeLabel={closeLabel ?? cancelLabel} class={className}>
	<form
		method="POST"
		{action}
		{enctype}
		class="grid gap-4"
		use:enhance={() => {
			busy = true;
			return async ({ result, update }) => {
				busy = false;
				if (result.type === 'failure') refused = String(result.data?.error ?? '');
				else open = false;
				await update({ reset: reset && result.type !== 'failure' });
			};
		}}>
		{#each Object.entries(hidden) as [name, value] (name)}<input type="hidden" {name} value={value ?? ''} />{/each}
		{#if refused}<div bind:this={notice}><Alert variant="destructive" formError>{refused}</Alert></div>{/if}
		{@render children?.()}
		<div class="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
			<Button variant="outline" onclick={() => (open = false)}>{cancelLabel}</Button>
			<Button type="submit" {variant} disabled={busy}>{submitLabel}</Button>
		</div>
	</form>
</Dialog>
