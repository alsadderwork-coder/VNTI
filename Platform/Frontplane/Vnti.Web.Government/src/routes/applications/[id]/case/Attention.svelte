<!-- ADR-090: what needs the officer, each point a link to its card. Points only repeat what the cards say. -->
<script lang="ts">
	import { TriangleAlert } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import type { Point } from './logic.js';

	let { d, points, ruleName, checkName }: { d: CaseDetail; points: Point[]; ruleName: (f: CaseDetail['findings'][number]) => string; checkName: (kind: string) => string } = $props();
	const { t, country, status } = $derived(i18n(page.data.locale));
	const MAX = 6;
	const waiting = $derived(d.submission?.stage === 'firstApproval' && !d.decision ? d.submission.waitingDestinations : []);
	const reconsidering = $derived(d.summary.status === 'UnderReconsideration');
	const lines = $derived([
		...(reconsidering ? [t('case.reconsideration.text')] : []),
		...(waiting.length ? [t('case.waitingBanner.text', { countries: waiting.map((w) => country(w.country)).join(t('common.listSeparator')) })] : []),
		...(points.some((p) => p.kind === 'employer') ? [t('case.employer.changedText')] : [])
	]);
	const title = $derived(points.length ? t(points.length === 1 ? 'case.attention.one' : 'case.attention.many', { count: points.length }) : reconsidering ? t('case.reconsideration.title') : t('case.waitingBanner.title'));
	const label = (p: Point) => (p.finding ? `${ruleName(p.finding)}: ${status(p.finding.outcome)}` : p.check ? t('case.attention.unavailable', { check: checkName(p.check) }) : t(`case.attention.${p.kind}` as never, { count: p.count ?? 0 }));
</script>

{#if points.length || lines.length}
	<section aria-label={title} class="flex flex-wrap items-center gap-3 rounded-xl border border-warning/40 bg-warning-subtle px-4 py-3">
		<TriangleAlert class="size-5 shrink-0 text-warning" aria-hidden="true" />
		<div class="min-w-0 flex-[1_1_20rem]">
			<p class="font-semibold">{title}</p>
			{#each lines as line, i (i)}<p class="text-sm">{line}</p>{/each}
		</div>
		{#if points.length}
			<ul class="flex flex-wrap gap-2">
				{#each points.slice(0, MAX) as p, i (i)}
					<li><a href={p.href} class="inline-flex min-h-10 items-center rounded-lg border border-warning/40 bg-card px-3 text-sm font-medium hover:bg-accent">{label(p)}</a></li>
				{/each}
				{#if points.length > MAX}<li><a href="#rules" class="inline-flex min-h-10 items-center rounded-lg border border-warning/40 bg-card px-3 text-sm font-medium hover:bg-accent">{t('case.attention.more', { count: points.length - MAX })}</a></li>{/if}
			</ul>
		{/if}
	</section>
{/if}
