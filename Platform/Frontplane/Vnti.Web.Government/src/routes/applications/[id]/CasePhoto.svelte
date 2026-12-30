<!-- ADR-076: a face photo of the applicant, small; a click shows it large. Every opening is audited by the node. -->
<script lang="ts">
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { href, name, small = false, fill = false }: { href: string; name: string; small?: boolean; /** As wide as its column. */ fill?: boolean } = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<DocumentViewer {href} {name} mediaType="image/jpeg" {t} variant="ghost" class={`h-auto min-h-0 shrink-0 rounded-lg p-0 hover:bg-transparent md:min-h-0 ${fill ? 'w-full' : ''}`}>
	<img src={href} alt="" loading="lazy" class={['rounded-lg border bg-muted object-cover', fill ? 'aspect-4/5 w-full' : small ? 'h-14 w-10.5' : 'h-32 w-24']} />
</DocumentViewer>
