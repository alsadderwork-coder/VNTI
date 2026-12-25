<!-- ADR-079: the picture of the page of a passport without a chip, for the reviewer. Each opening is audited. -->
<script lang="ts">
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { documentId }: { documentId: string } = $props();
	const { t } = $derived(i18n(page.data.locale));
	const href = $derived(`/profiles/passports/page-picture/${documentId}`);
</script>

<figure class="grid gap-1 text-xs text-muted-foreground">
	<DocumentViewer {href} name={t('prof.pass.page')} mediaType="image/jpeg" {t} variant="ghost" class="h-auto min-h-0 rounded-lg p-0 hover:bg-transparent md:min-h-0">
		<img src={href} alt="" loading="lazy" class="h-56 max-w-full rounded-lg border bg-muted object-contain" />
	</DocumentViewer>
	<figcaption>{t('prof.pass.page')}</figcaption>
</figure>
