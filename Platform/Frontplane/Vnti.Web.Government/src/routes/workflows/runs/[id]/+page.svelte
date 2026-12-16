<script lang="ts">
	import { untrack } from 'svelte';
	import { page } from '$app/state';
	import { ArrowLeft, History } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import { buttonClass } from '@vnti/ui/button.svelte';
	import FlowDesigner from '#lib/designer/FlowDesigner.svelte';
	import type { Catalogue } from '#lib/designer/types.js';
	import { STEP_TYPES } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');
	const d = $derived(data.detail);
	let steps = $state(untrack(() => data.detail.workflow));
	// Without catalogue rights the canvas still draws, with plain names.
	const plain = (code: string) => ({ en: code, ar: code });
	const catalogue = $derived<Catalogue>(
		data.catalogue ?? {
			stepTypes: STEP_TYPES.map((code) => ({ code, category: 'work', icon: 'activity', tone: 'muted', name: plain(code), description: plain(''), waits: false, inParallel: false, fields: [] })),
			activities: [],
			facts: [],
			operators: {},
			outcomes: [],
			httpMethods: [],
			sendableFacts: []
		}
	);
	const run = $derived(new Map(d.history.map((h, i) => [h.stepId, { outcome: h.outcome, order: i + 1 }])));
</script>

<div class="grid gap-4">
	<div class="flex flex-wrap items-center gap-3 animate-enter">
		<a class={buttonClass('ghost', 'sm')} href="/workflows/runs" aria-label={t('common.back')}><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<span class="brand-gradient flex size-9 items-center justify-center rounded-lg text-white"><History class="size-4" /></span>
		<div class="grid">
			<span class="font-mono text-lg font-semibold">{d.run.applicationNumber}</span>
			<span class="text-xs text-muted-foreground"><code>{d.run.productCode}</code> v{d.run.productVersion} · {f.dateTime(d.run.startedAt)}</span>
		</div>
		<Badge variant={d.run.status === 'Completed' ? 'success' : d.run.status === 'Failed' ? 'destructive' : 'warning'}>{status(d.run.status)}</Badge>
		<a class="{buttonClass('outline', 'sm')} ms-auto" href={`/applications/${d.run.applicationId}`}>{t('runs.openCase')}</a>
	</div>
	<div class="h-[28rem]">
		<FlowDesigner bind:steps {catalogue} {run} readonly {locale} {t} />
	</div>
	<div class="grid gap-4 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
		<Card class="p-4">
			<h2 class="font-semibold">{t('runs.history')}</h2>
			<ol class="relative grid gap-2 border-s ps-5 stagger">
				{#each d.history as h, i (i)}
					<li class="relative text-sm">
						<span class="absolute -start-[1.6rem] top-1 size-3 rounded-full border-2 border-background bg-primary"></span>
						<div class="flex flex-wrap items-center gap-2"><code class="text-xs">{h.stepId}</code><Badge variant="secondary">{h.stepType}</Badge><span class="font-medium">{h.outcome}</span><span class="ms-auto text-xs text-muted-foreground">{f.dateTime(h.occurredAt)}</span></div>
						{#if h.detail}<div class="text-xs text-muted-foreground">{h.detail}</div>{/if}
					</li>
				{/each}
			</ol>
		</Card>
		<div class="grid content-start gap-4">
			<Card class="p-4">
				<h2 class="font-semibold">{t('runs.waits')}</h2>
				{#each d.waits as w (w.stepId + w.createdAt)}
					<div class="flex flex-wrap items-center gap-2 text-sm"><code class="text-xs">{w.stepId}</code><Badge variant="secondary">{w.kind}</Badge>{#if w.eventName}<span>{w.eventName}</span>{/if}<Badge variant={w.status === 'Pending' ? 'warning' : 'secondary'}>{status(w.status)}</Badge>{#if w.dueAt}<span class="text-xs text-muted-foreground">{f.dateTime(w.dueAt)}</span>{/if}</div>
				{:else}<p class="text-sm text-muted-foreground">{t('runs.noWaits')}</p>{/each}
			</Card>
			<Card class="p-4">
				<h2 class="font-semibold">{t('runs.facts')}</h2>
				<p class="text-xs text-muted-foreground">{t('runs.factsHelp')}</p>
				<dl class="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-x-3 gap-y-1 text-xs">
					{#each Object.entries(d.facts) as [k, v] (k)}<dt class="truncate font-mono text-muted-foreground">{k}</dt><dd class="truncate font-mono">{v}</dd>{:else}<dd class="text-muted-foreground">-</dd>{/each}
				</dl>
			</Card>
		</div>
	</div>
</div>
