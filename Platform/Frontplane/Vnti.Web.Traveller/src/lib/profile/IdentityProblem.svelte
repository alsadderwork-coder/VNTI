<script lang="ts">
	import Alert from '@vnti/ui/alert.svelte';

	/** ADR-077: why the identity check did not pass, one line per check; on a test system also where to see the exact detail. */
	let { text, registerUrl = null, t, class: className }: { text: string; registerUrl?: string | null; t: (key: string) => string; class?: string } = $props();
	const lines = $derived(text.split('\n'));
</script>

<Alert variant="destructive" title={lines.length > 1 ? lines[0] : undefined} class={className}>
	{#if lines.length > 1}
		<ul class="grid list-disc gap-1 ps-4">{#each lines.slice(1) as line (line)}<li>{line}</li>{/each}</ul>
	{:else}{text}{/if}
	{#if registerUrl}
		<p class="mt-2 border-t border-destructive/20 pt-2 text-xs text-muted-foreground">{t('profile.identity.register')} <a class="font-medium text-primary underline" href={registerUrl} target="_blank" rel="noopener">{t('profile.identity.registerLink')}</a></p>
	{/if}
</Alert>
