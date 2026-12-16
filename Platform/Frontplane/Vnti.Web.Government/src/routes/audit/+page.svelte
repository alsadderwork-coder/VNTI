<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import type { PageProps } from './$types';

	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<div class="grid gap-6">
	<h1 class="text-2xl font-semibold">{t('nav.audit')}</h1>
	<Card>
		<CardHeader><CardTitle>{t('audit.verify')}</CardTitle><CardDescription>{t('audit.verify.description')}</CardDescription></CardHeader>
		<CardContent><pre dir="ltr" class="overflow-x-auto text-xs">{JSON.stringify(data.verify, null, 2)}</pre></CardContent>
	</Card>
	<Card>
		<CardHeader><CardTitle>{t('audit.head')}</CardTitle><CardDescription>{t('audit.head.description')}</CardDescription></CardHeader>
		<CardContent><pre dir="ltr" class="overflow-x-auto text-xs">{JSON.stringify(data.head, null, 2)}</pre></CardContent>
	</Card>
</div>
