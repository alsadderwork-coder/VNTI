<script lang="ts">
	import { ShieldCheck } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail, ScreeningHit } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Row from './Row.svelte';

	let { d, checks, checkName, mine, nm, onresolve, class: className }: { d: CaseDetail; checks: CaseDetail['checks']; checkName: (kind: string) => string; mine: boolean; nm: (id: string | null) => string; onresolve: (hit: ScreeningHit) => void; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const hits = $derived([...d.screeningHits].sort((a, b) => Number(b.status === 'Unresolved') - Number(a.status === 'Unresolved')));
	const applicant = $derived(d.package?.applicant);
	const matched = (name: string) => (name === 'passport' ? t('case.hit.passportName') : `${t(`case.hit.purpose.${name.split(':')[0]}` as never)} (${name.split(':')[1] ?? ''})`);
</script>

<CaseCard id="screening" icon={ShieldCheck} title={t('case.screening')} description={t('case.screening.help')} class={className}>
	{#each hits as h (h.id)}
		<div class={['grid gap-2 rounded-lg border p-3 text-sm', h.status === 'Unresolved' && 'border-destructive/40 bg-destructive/5']}>
			<div class="flex flex-wrap items-center justify-between gap-2">
				<span class="font-semibold">{h.source} <span class="text-xs font-normal text-muted-foreground">({h.sourceKind}, {t('case.hits.list', { version: h.listVersion })})</span></span>
				<Badge variant={h.status === 'Unresolved' || h.status === 'Confirmed' ? 'destructive' : 'outline'}>{status(h.status)}</Badge>
			</div>
			<div class="text-xs">{t('case.hits.match', { type: status(h.matchType), confidence: h.confidence.toFixed(2), when: fmt.dateTime(h.observedAt) })}</div>
			<dl class="grid grid-cols-2 gap-3 text-xs">
				<div><dt class="text-muted-foreground">{t('case.screening.traveller')}</dt><dd class="font-medium break-words"><bdi>{applicant ? `${applicant.givenNames} ${applicant.surname}` : d.summary.applicantName}</bdi>{#if applicant}<br />{fmt.date(applicant.dateOfBirth)}, {applicant.nationality}{/if}</dd></div>
				<div><dt class="text-muted-foreground">{t('case.screening.list')}</dt><dd class="font-mono break-words"><bdi dir="ltr">{h.matchAttributes}</bdi></dd></div>
			</dl>
			{#if h.matchedName}<div class="text-xs text-muted-foreground">{t('case.hit.matchedName', { name: matched(h.matchedName) })}</div>{/if}
			{#if h.status === 'Unresolved' && mine}
				<!-- OP item 15: only the person holding the case resolves a hit (ADR-085). -->
				<div><Button size="sm" onclick={() => onresolve(h)}>{t('case.hits.resolve')}</Button></div>
			{:else if h.status !== 'Unresolved'}
				<div class="text-xs text-muted-foreground">{t('case.hits.resolvedBy', { name: nm(h.resolvedBy), resolution: h.resolution ?? '' })}</div>
			{/if}
		</div>
	{/each}
	{#if checks.length}
		<ul>
			{#each checks as c (c.checkKind)}
				<Row title={checkName(c.checkKind)} note={[c.detail, c.provider, c.reference, fmt.dateTime(c.completedAt)].filter(Boolean).join(', ')}><Badge variant={c.status === 'Unavailable' ? 'warning' : (statusVariant(c.resultCode) as never)}>{c.status === 'Unavailable' ? status('Unavailable') : status(c.resultCode)}</Badge></Row>
			{/each}
		</ul>
	{/if}
	{#if applicant}
		<p class="mt-auto border-t pt-3 text-xs text-muted-foreground">{t('case.screening.names')} <bdi>{[`${applicant.givenNames} ${applicant.surname}`, ...(applicant.names ?? []).map((n) => `${n.givenNames} ${n.surname}`)].join(t('common.listSeparator'))}</bdi></p>
	{/if}
	{#if hits.length}<p class="text-xs text-muted-foreground">{t('case.hits.description')}</p>{/if}
</CaseCard>
