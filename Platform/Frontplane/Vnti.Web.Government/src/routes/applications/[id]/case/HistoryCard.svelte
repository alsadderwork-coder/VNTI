<!--
	ADR-098: what happened, in short plain steps, newest first: as many as fit beside the first column (at least three), so
	both columns end at the same height and nothing scrolls inside. "Show more" opens all of them in a side panel; the
	codes of the workflow stay on its own page.
-->
<script lang="ts">
	import { ChevronRight, History } from '@lucide/svelte';
	import Button from '@vnti/ui/button.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import { historyOf } from './logic.js';

	let { d, nm, checkName, mine, countryRequests, class: className }: { d: CaseDetail; nm: (id: string) => string; checkName: (kind: string) => string; mine: boolean; countryRequests: number; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const LEAST = 3;
	const entries = $derived(historyOf(d, { t: t as never, status, checkName, nm }));
	let all = $state(false);
	let box = $state<HTMLElement | null>(null);
	let list = $state<HTMLElement | null>(null);
	let shown = $state(LEAST);
	let least = $state(0);

	// How many whole steps the place holds. The list is laid out in full and what does not fit is hidden, so nothing jumps.
	$effect(() => {
		if (!box || !list) return;
		void entries;
		const fit = () => {
			const ends = [...list!.children].map((x) => (x as HTMLElement).offsetTop + (x as HTMLElement).offsetHeight);
			least = ends[Math.min(LEAST, ends.length) - 1] ?? 0;
			shown = Math.max(LEAST, ends.filter((end) => end <= box!.clientHeight + 1).length);
		};
		const watch = new ResizeObserver(fit);
		watch.observe(box);
		watch.observe(list);
		return () => watch.disconnect();
	});
</script>

{#snippet step(e: (typeof entries)[number], full: boolean)}
	<div class="flex items-baseline justify-between gap-2">
		<div class="min-w-0 font-medium break-words">{e.title}</div>
		<time datetime={e.at} class="shrink-0 text-xs text-muted-foreground">{fmt.dateTime(e.at)}</time>
	</div>
	{#if e.note}<div class={['text-xs text-muted-foreground', !full && 'line-clamp-1']} dir="auto">{e.note}</div>{/if}
{/snippet}

<CaseCard id="history" icon={History} title={t('case.history')} fill class={className}>
	{#each d.waits ?? [] as w (w.stepId + w.createdAt)}
		<div class="rounded-lg border border-info/30 bg-info-subtle px-3 py-2 text-sm">
			{w.kind === 'Timer' ? t('case.wait.timer', { due: w.dueAt ? fmt.dateTime(w.dueAt) : '' }) : t('case.wait.event', { event: w.eventName ? checkName(w.eventName) : '' })}{#if w.kind === 'Event' && w.dueAt}{t('case.wait.timeout', { due: fmt.dateTime(w.dueAt) })}{/if}
			{#if w.kind === 'Event' && w.eventName !== 'paymentConfirmed' && mine}
				<form method="POST" action="?/signal" class="mt-1"><input type="hidden" name="event" value={w.eventName} /><Button type="submit" size="sm" variant="outline">{t('case.wait.signal')}</Button></form>
			{/if}
		</div>
	{/each}
	<div bind:this={box} class="relative min-h-36 flex-1 basis-0 overflow-hidden print:overflow-visible" style:min-height={least ? `${least}px` : undefined}>
		<ol bind:this={list} class="relative">
			{#each entries as e, i (e.key)}<li class={['border-t py-2 text-sm first:border-t-0 first:pt-0', i >= shown && 'invisible print:visible']}>{@render step(e, false)}</li>{/each}
		</ol>
	</div>
	<Button variant="outline" size="sm" class="w-full print:hidden" onclick={() => (all = true)}>{t('case.history.more')}<ChevronRight class="size-4 rtl:rotate-180" /></Button>
</CaseCard>

<Dialog bind:open={all} title={t('case.history.title')} closeLabel={t('ui.close')} class="inset-y-0 start-auto end-0 top-0 h-dvh max-h-dvh w-full max-w-md translate-y-0 content-start rounded-none border-y-0 border-e-0 ltr:translate-x-0 rtl:translate-x-0">
	<ol>
		{#each entries as e (e.key)}<li class="border-t py-2.5 text-sm first:border-t-0 first:pt-0">{@render step(e, true)}</li>{/each}
	</ol>
	<div class="grid gap-2 border-t pt-3 text-sm font-medium text-primary">
		{#if d.workflowRunId}<a class="hover:underline" href={`/workflows/runs/${d.workflowRunId}`}>{t('case.history.run')}</a>{/if}
		<!-- OP item 13: requests to other countries live on the Country requests page; the case links to them. -->
		<a class="hover:underline" href={`/cross-border?application=${encodeURIComponent(d.summary.applicationNumber)}`}>{t('case.countryRequests', { count: countryRequests })}</a>
	</div>
</Dialog>
