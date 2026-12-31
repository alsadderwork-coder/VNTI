<!-- ADR-089, ADR-090: who the case is about, the time left, and the person's actions, always in view at the bottom. -->
<script lang="ts">
	import { Clock } from '@lucide/svelte';
	import type { Snippet } from 'svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import { duration, twoLetter } from './logic.js';

	let { d, points, actions }: { d: CaseDetail; points: { href: string }[]; actions?: Snippet } = $props();
	const { t, country } = $derived(i18n(page.data.locale));
	let now = $state(Date.now());
	$effect(() => {
		const every = setInterval(() => (now = Date.now()), 60_000);
		return () => clearInterval(every);
	});
	const time = $derived.by(() => {
		const locale = page.data.locale;
		if (d.authorisation?.status === 'Active') {
			const left = new Date(d.authorisation.validUntil).getTime() - now;
			return left > 0 ? { label: t('case.bar.valid'), value: duration(left, locale), tone: '' } : null;
		}
		if (d.decision || !d.summary.decisionDueAt) return null;
		const due = new Date(d.summary.decisionDueAt).getTime();
		// ADR-098: the clock stands still while the traveller has to answer.
		if (d.summary.decisionPausedAt) return { label: t('case.bar.paused'), value: duration(Math.max(0, due - new Date(d.summary.decisionPausedAt).getTime()), locale), tone: '' };
		const soon = !!d.summary.decisionWarnAt && now >= new Date(d.summary.decisionWarnAt).getTime();
		return { label: t(due >= now ? 'case.bar.left' : 'case.bar.late'), value: duration(Math.abs(due - now), locale), tone: due < now ? 'late' : soon ? 'soon' : '' };
	});
	const p = $derived(d.package);
</script>

<div class={['sticky bottom-3 z-10 flex flex-wrap items-center gap-x-6 gap-y-2 rounded-xl border bg-card/95 px-4 py-3 shadow-md backdrop-blur print:hidden', time?.tone === 'late' ? 'border-destructive ring-1 ring-destructive' : time?.tone === 'soon' && 'border-warning ring-1 ring-warning']}>
	{#if time}
		<div class={['flex items-center gap-2 rounded-lg', time.tone === 'late' ? 'bg-destructive px-3 py-1 text-white dark:text-black' : time.tone === 'soon' && 'bg-warning-subtle px-3 py-1']}>
			<Clock class={['size-4', time.tone === 'soon' ? 'text-warning' : !time.tone && 'text-primary']} aria-hidden="true" />
			<div><div class={['text-xs', time.tone !== 'late' && 'text-muted-foreground']}>{time.label}</div><div class="text-sm font-semibold">{time.value}</div></div>
		</div>
	{/if}
	<div class="hidden min-w-0 flex-wrap items-center gap-2 text-sm md:flex">
		<strong><bdi>{p ? `${p.applicant.givenNames} ${p.applicant.surname}` : d.summary.applicantName}</bdi></strong>
		{#if p}<span class="text-muted-foreground"><bdi dir="ltr" class="font-mono">{p.document.number}</bdi>, {country(twoLetter(p.document.issuingCountry))}</span>{/if}
		{#if d.risk}<Badge variant={d.risk.level === 'low' ? 'success' : d.risk.level === 'medium' ? 'warning' : 'destructive'}>{t('case.risk', { level: t(`risk.level.${d.risk.level}`) })}</Badge>{/if}
		{#if points.length}<a href={points[0].href} title={t('case.toFirst')} class="rounded-full"><Badge variant="warning">{t('case.rules.review', { count: points.length })}</Badge></a>{/if}
	</div>
	{#if actions}<div role="toolbar" aria-label={t('case.actionBar')} class="ms-auto flex flex-wrap items-center justify-end gap-2">{@render actions()}</div>{/if}
</div>
