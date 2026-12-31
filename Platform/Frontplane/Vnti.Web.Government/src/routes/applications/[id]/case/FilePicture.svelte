<!-- ADR-098: a small picture of a document, made by the node: the first page of a PDF, or the photo. Without one, the icon of the file type. -->
<script lang="ts">
	import { FileImage, FileText } from '@lucide/svelte';

	let { src, mediaType }: { src: string; mediaType: string } = $props();
	let img = $state<HTMLImageElement | null>(null);
	let none = $state(false);
	const Icon = $derived(mediaType === 'application/pdf' ? FileText : FileImage);
	// Listened to here, not in the markup: the server would write an inline handler there, which the portal's policy forbids.
	// The picture can also have failed before the page was ready to hear of it.
	$effect(() => {
		if (!img) return;
		if (img.complete && img.naturalWidth === 0) none = true;
		const failed = () => (none = true);
		img.addEventListener('error', failed);
		return () => img?.removeEventListener('error', failed);
	});
</script>

<span class="flex aspect-4/3 w-full items-center justify-center overflow-hidden bg-muted text-muted-foreground">
	{#if none}<Icon class="size-10" />{:else}<img bind:this={img} {src} alt="" loading="lazy" class="size-full object-cover object-top" />{/if}
</span>
