<!-- ADR-097: for the country's own citizen, where the application goes on to and what it waits for. Trips to those countries, and what they decide, are theirs. -->
<script lang="ts">
	import { Plane } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Row from './Row.svelte';

	let { d }: { d: CaseDetail } = $props();
	const { t, country } = $derived(i18n(page.data.locale));
	const state = $derived(!d.decision || d.summary.status === 'UnderReconsideration' ? 'waiting' : d.decision.outcome === 'Grant' ? 'sent' : 'notSent');
</script>

<CaseCard id="travel" icon={Plane} title={t('case.travel')} description={t('case.countries.help')}>
	<ul>
		{#each d.submission?.waitingDestinations ?? [] as w (w.country)}
			<Row title={country(w.country)}><Badge variant={state === 'sent' ? 'success' : 'secondary'}>{t(`case.countries.${state}`)}</Badge></Row>
		{/each}
	</ul>
</CaseCard>
