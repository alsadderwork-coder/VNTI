<!--
	Ahmad 23 December 2026: an uploaded document opens in a viewer, with no need to download it. Pictures are shown as
	they are and a PDF in the browser's own PDF viewer; both come from this portal, never from another address. Phones
	that cannot show a PDF inside a page use "Open in a new tab".
-->
<script lang="ts">
	import type { Snippet } from 'svelte';
	import { Download, ExternalLink, Eye } from '@lucide/svelte';
	import Button, { type ButtonSize, type ButtonVariant } from './button.svelte';
	import Dialog from './dialog.svelte';

	let {
		href,
		name,
		mediaType,
		t,
		variant = 'outline',
		size = 'sm',
		class: className,
		children,
		details
	}: {
		/** The portal's own address of the file. */
		href: string;
		name: string;
		mediaType: string;
		t: (key: string, values?: Record<string, string | number>) => string;
		variant?: ButtonVariant;
		size?: ButtonSize;
		class?: string;
		/** What the button shows; an eye and "View" when left out. */
		children?: Snippet;
		/** More about the file, under it. */
		details?: Snippet;
	} = $props();

	let open = $state(false);
	const image = $derived(mediaType.startsWith('image/'));
	const pdf = $derived(mediaType === 'application/pdf');
</script>

<Button {variant} {size} class={className} onclick={() => (open = true)} aria-label={t('ui.viewer.open', { name })}>
	{#if children}{@render children()}{:else}<Eye />{t('ui.viewer.view')}{/if}
</Button>
<Dialog bind:open title={name} closeLabel={t('ui.close')} class={pdf ? 'max-w-5xl' : 'w-auto max-w-[min(64rem,calc(100%-2rem))] min-w-[min(20rem,calc(100%-2rem))]'}>
	{#if image}
		<div class="flex justify-center rounded-lg bg-muted p-2"><img src={href} alt={name} class="max-h-[70dvh] max-w-full rounded object-contain" /></div>
	{:else if pdf}
		<iframe src={href} title={name} class="h-[72dvh] w-full rounded-lg border bg-muted"></iframe>
	{:else}
		<p class="text-sm text-muted-foreground">{t('ui.viewer.unsupported')}</p>
	{/if}
	{#if details}<div class="grid gap-1 text-xs break-words text-muted-foreground">{@render details()}</div>{/if}
	{#snippet footer()}
		<a class="inline-flex items-center gap-1.5 text-sm font-medium text-primary hover:underline" href={`${href}${href.includes('?') ? '&' : '?'}download=1`} download={name}><Download class="size-4" />{t('ui.viewer.download')}</a>
		{#if image || pdf}<a class="inline-flex items-center gap-1.5 text-sm font-medium text-primary hover:underline" {href} target="_blank" rel="noopener noreferrer"><ExternalLink class="size-4" />{t('ui.viewer.newTab')}</a>{/if}
	{/snippet}
</Dialog>
