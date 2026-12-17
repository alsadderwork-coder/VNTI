<script lang="ts">
	import { FileSearch } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
	const chains = $derived([[t('prof.audit.home'), data.result.home], [t('prof.audit.vault'), data.result.vault]] as const);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.audit')} subtitle={t('prof.audit.description')} icon={FileSearch} />
	<Table columns={[t('prof.audit.store'), t('prof.audit.intact'), t('prof.audit.checked'), t('prof.audit.problem')]}>
		{#each chains as [store, chain] (store)}
			<tr>
				<td class="font-medium">{store}</td>
				<td><Badge variant={chain.isIntact ? 'success' : 'destructive'}>{chain.isIntact ? t('prof.audit.yes') : t('prof.audit.brokenFrom', { n: chain.firstBrokenSequence ?? '-' })}</Badge></td>
				<td>{chain.eventsChecked}</td>
				<td>{chain.problem ?? ''}</td>
			</tr>
		{/each}
	</Table>
</div>
