<!-- ADR-095: what the traveller's home country says about its citizen: its risk level and a note, nothing else. It never enters this country's own assessment. -->
<script lang="ts">
	import { Landmark } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import { twoLetter } from './logic.js';

	let { a, class: className }: { a: NonNullable<NonNullable<CaseDetail['package']>['homeAssessment']>; class?: string } = $props();
	const { t, country } = $derived(i18n(page.data.locale));
	const name = $derived(country(twoLetter(a.country)));
</script>

<CaseCard id="home-assessment" icon={Landmark} title={t('case.home.title', { country: name })} description={t('case.home.help')} class={className}>
	{#if a.state === 'given' && a.level}
		<div class="flex items-center gap-2 text-sm"><span>{t('case.riskLevel')}</span><Badge variant={a.level === 'low' ? 'success' : a.level === 'medium' ? 'warning' : 'destructive'}>{t(`risk.level.${a.level}` as never)}</Badge></div>
		{#if a.note}<div class="rounded-lg bg-muted px-3 py-2 text-sm"><div class="text-xs text-muted-foreground">{t('case.home.note')}</div><p dir="auto" class="break-words">{a.note}</p></div>{/if}
	{:else}
		<div><Badge variant="secondary">{t(a.state === 'not-shared' ? 'case.home.notShared' : 'case.home.notAssessed')}</Badge></div>
		<p class="text-sm text-muted-foreground">{t(a.state === 'not-shared' ? 'case.home.notSharedHelp' : 'case.home.notAssessedHelp', { country: name })}</p>
	{/if}
</CaseCard>
