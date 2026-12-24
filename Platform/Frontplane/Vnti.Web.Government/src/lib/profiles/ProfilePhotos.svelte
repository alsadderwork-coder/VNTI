<!-- ADR-076: the passport photo and selfie of a profile under identity review, for the reviewer. Each opening is audited. -->
<script lang="ts">
	import DocumentViewer from '@vnti/ui/document-viewer.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { FacePhoto } from '#lib/types.js';

	let { travellerId, photos, title }: { travellerId: string; photos: FacePhoto[]; title?: string } = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-1.5">
	{#if title}<div class="text-sm font-medium">{title}</div>{/if}
	<div class="flex flex-wrap gap-3">
		{#each photos as p (p.kind)}
			{@const href = `/profiles/photos/${travellerId}/${p.kind}`}
			<figure class="grid gap-1 text-xs text-muted-foreground">
				<DocumentViewer {href} name={t(`case.photo.${p.kind}`)} mediaType="image/jpeg" {t} variant="ghost" class="h-auto min-h-0 rounded-lg p-0 hover:bg-transparent md:min-h-0">
					<img src={href} alt="" loading="lazy" class="h-32 w-24 rounded-lg border bg-muted object-cover" />
				</DocumentViewer>
				<figcaption>{t(`case.photo.${p.kind}`)}</figcaption>
			</figure>
		{:else}
			<p class="text-xs text-muted-foreground">{t('case.photo.none')}</p>
		{/each}
	</div>
</div>
