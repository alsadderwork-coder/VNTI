<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Globe2 } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, country } = $derived(i18n(data.locale));
</script>

<PageHeader title={t('co.title')} subtitle={t('co.lead')} icon={Globe2} />
<Alert class="mt-4">{t('co.legal')}</Alert>
<div class="mt-4">
	{#if data.countries.length === 0}
		<EmptyState title={t('co.empty')} icon={Globe2} />
	{:else}
		<Table columns={[t('common.country'), t('co.secret')]}>
			{#each data.countries as c (c.code)}
				<tr>
					<td><span class="font-mono text-xs">{c.code}</span> {country(c.code) || c.name}</td>
					<td><Badge variant={c.hasSecret ? 'success' : 'destructive'}>{c.hasSecret ? t('co.configured') : t('co.missing')}</Badge></td>
				</tr>
			{/each}
		</Table>
	{/if}
</div>
