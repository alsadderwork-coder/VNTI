<script lang="ts">
	import { BriefcaseBusiness } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail, Employer } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Field from './Field.svelte';
	import { twoLetter } from './logic.js';

	let { d, changed, class: className }: { d: CaseDetail; changed: boolean; class?: string } = $props();
	const { t, f: fmt, country } = $derived(i18n(page.data.locale));
	const e = $derived(d.package?.employer);
	const earlier = $derived([...(d.previousEmployers ?? [])].reverse());
	// Ahmad 22 December 2026: the employment status first; the company only where the traveller names one.
	const state = (x: Employer) => t(`employment.${x.status ?? 'employed'}` as never);
	const line = (x: Employer) => [state(x), x.organisation, x.role, x.country && country(twoLetter(x.country)), x.registrationNumber].filter(Boolean).join(', ');
</script>

<CaseCard id="employment" icon={BriefcaseBusiness} title={t('case.employment')} description={t('case.employment.help')} class={className}>
	{#if changed}
		<div class="rounded-lg border border-warning/40 bg-warning-subtle px-3 py-2 text-sm">
			<p class="font-semibold">{t('case.employment.changed')}</p>
			<p>{t('case.employer.changedText')}</p>
			<p>{earlier.length ? t('case.employment.before', { employer: line(earlier[0].employer) }) : t('case.employment.beforeUnknown')}</p>
		</div>
	{/if}
	{#if e}
		<dl class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,11rem),1fr))] gap-x-4 gap-y-3">
			<Field label={t('apps.status')}>{state(e)}</Field>
			{#if e.organisation}<Field label={t('case.employment.organisation')}><bdi>{e.organisation}</bdi></Field>{/if}
			{#if e.role}<Field label={t('case.employment.role')}><bdi>{e.role}</bdi></Field>{/if}
			{#if e.country}<Field label={t('case.employment.country')}>{country(twoLetter(e.country))}</Field>{/if}
			{#if e.registrationNumber}<Field label={t('case.employment.registration')} mono><bdi dir="ltr">{e.registrationNumber}</bdi></Field>{/if}
		</dl>
	{:else}<p class="text-sm">{t(earlier.length || changed ? 'case.employer.removed' : 'case.employment.none')}</p>{/if}
	{#if earlier.length > (changed ? 1 : 0)}
		<div class="grid gap-1 border-t pt-3 text-xs text-muted-foreground">
			<h3 class="font-medium">{t('case.employment.earlier')}</h3>
			{#each earlier.slice(changed ? 1 : 0) as x (x.replacedAt)}<p><bdi>{line(x.employer)}</bdi> ({t('case.employment.until', { date: fmt.date(x.replacedAt) })})</p>{/each}
		</div>
	{/if}
</CaseCard>
