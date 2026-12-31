<!-- ADR-098 (Ahmad 31 December 2026): removing one thing is a bin icon, and always a question first. Screen readers read the word. -->
<script lang="ts">
	import Button from '@vnti/ui/button.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { Trash2 } from '@lucide/svelte';

	let {
		label,
		title,
		description,
		confirm,
		keep,
		action,
		hidden = {},
		onremove
	}: {
		/** What the bin removes, for screen readers and as the hint of the icon. */
		label: string;
		title: string;
		description?: string;
		confirm: string;
		keep: string;
		/** The form action that removes it; without one `onremove` is called. */
		action?: string;
		hidden?: Record<string, string>;
		onremove?: () => void;
	} = $props();
	let asking = $state(false);
</script>

<Button type="button" variant="ghost" size="icon" class="shrink-0 text-destructive hover:text-destructive" aria-label={label} title={label} onclick={() => (asking = true)}><Trash2 /></Button>
{#if action}
	<FormDialog bind:open={asking} {title} {description} {action} {hidden} submitLabel={confirm} cancelLabel={keep} variant="destructive" />
{:else}
	<Dialog bind:open={asking} {title} {description} closeLabel={keep}>
		{#snippet footer()}
			<Button variant="outline" onclick={() => (asking = false)}>{keep}</Button>
			<Button variant="destructive" onclick={() => ((asking = false), onremove?.())}>{confirm}</Button>
		{/snippet}
	</Dialog>
{/if}
