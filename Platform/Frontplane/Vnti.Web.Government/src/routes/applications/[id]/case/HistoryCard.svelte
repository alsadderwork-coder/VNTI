<!-- ADR-090: case, workflow, authorisation and employer in one list, newest first. The list scrolls, so it fills its column and hides nothing. -->
<script lang="ts">
	import { History } from '@lucide/svelte';
	import Button from '@vnti/ui/button.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';

	let { d, nm, mine, countryRequests, class: className }: { d: CaseDetail; nm: (id: string) => string; mine: boolean; countryRequests: number; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const entries = $derived(
		[
			...d.events.map((e) => ({ at: e.occurredAt, kind: 'case', title: e.from ? t('case.history.change', { from: status(e.from), to: status(e.to) }) : status(e.to), note: [t('case.history.by', { actor: nm(e.actor) }), e.reason].filter(Boolean).join(', ') })),
			...(d.authorisationHistory ?? []).map((e) => ({ at: e.occurredAt, kind: 'authorisation', title: t('case.history.authorisation', { status: status(e.status) }), note: [t('case.history.by', { actor: nm(e.actor) }), e.reason].filter(Boolean).join(', ') })),
			...(d.previousEmployers ?? []).map((e) => ({ at: e.replacedAt, kind: 'employer', title: t('case.employer.changed'), note: '' })),
			...d.workflowLog.map((l) => ({ at: l.occurredAt, kind: 'workflow', title: `${l.stepId}: ${l.outcome}`, note: [l.stepType, l.detail].filter(Boolean).join(', ') }))
		]
			.map((e, i) => ({ ...e, i }))
			.sort((a, b) => b.at.localeCompare(a.at) || b.i - a.i)
	);
</script>

<CaseCard id="history" icon={History} title={t('case.history')} description={t('case.history.all', { count: entries.length })} class={className}>
	{#each d.waits ?? [] as w (w.stepId + w.createdAt)}
		<div class="rounded-lg border border-info/30 bg-info-subtle px-3 py-2 text-sm">
			<span class="font-mono text-xs">{w.stepId}</span>:
			{w.kind === 'Timer' ? t('case.wait.timer', { due: w.dueAt ? fmt.dateTime(w.dueAt) : '' }) : t('case.wait.event', { event: w.eventName ?? '' })}{#if w.kind === 'Event' && w.dueAt}{t('case.wait.timeout', { due: fmt.dateTime(w.dueAt) })}{/if}
			{#if w.kind === 'Event' && w.eventName !== 'paymentConfirmed' && mine}
				<form method="POST" action="?/signal" class="mt-1"><input type="hidden" name="event" value={w.eventName} /><Button type="submit" size="sm" variant="outline">{t('case.wait.signal')}</Button></form>
			{/if}
		</div>
	{/each}
	<!-- Taken out of the flow on wide screens so that the list never makes the column longer than the others. -->
	<div class="relative min-h-72 flex-1">
		<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
		<ol tabindex="0" aria-label={t('case.history')} class="absolute inset-0 overflow-y-auto pe-2 print:static">
			{#each entries as e (e.kind + e.i)}
				<li class="grid grid-cols-[6.5rem_minmax(0,1fr)] gap-3 border-t py-2 text-sm first:border-t-0 first:pt-0">
					<time datetime={e.at} class="text-xs text-muted-foreground">{fmt.dateTime(e.at)}</time>
					<div class="min-w-0 break-words"><div class={[e.kind === 'workflow' ? 'text-xs' : 'font-medium']}>{e.title}</div>{#if e.note}<div class="text-xs text-muted-foreground" dir="auto">{e.note}</div>{/if}</div>
				</li>
			{/each}
		</ol>
	</div>
	<div class="flex flex-wrap gap-x-5 gap-y-1 text-sm font-medium text-primary">
		{#if d.workflowRunId}<a class="hover:underline" href={`/workflows/runs/${d.workflowRunId}`}>{t('case.history.run')}</a>{/if}
		<!-- OP item 13: requests to other countries live on the Country requests page; the case links to them. -->
		<a class="hover:underline" href={`/cross-border?application=${encodeURIComponent(d.summary.applicationNumber)}`}>{t('case.countryRequests', { count: countryRequests })}</a>
	</div>
</CaseCard>
