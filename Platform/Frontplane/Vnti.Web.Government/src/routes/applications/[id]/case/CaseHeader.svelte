<script lang="ts">
	import { ArrowLeft, Check, CreditCard, TriangleAlert, UserRound } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import { shownStatuses } from '#lib/cases/status.js';
	import { checkGroups, needsReview, stepsOf } from './logic.js';

	let { d, mine, holder, back }: { d: CaseDetail; mine: boolean; holder: string; back: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const s = $derived(d.summary);
	const steps = $derived(stepsOf(d));
	// ADR-098: the step says how many rules need a look and leads to the first of them.
	const toReview = $derived(checkGroups(d).flatMap((g) => g.rows).filter((r) => r.findings.some((f) => needsReview(f.outcome))));
	const renews = $derived(d.package?.renewsApplicationNumber);
</script>

{#snippet fact(label: string, value: string)}
	<div><dt class="text-xs text-muted-foreground">{label}</dt><dd class="text-sm font-medium">{value}</dd></div>
{/snippet}

<header class="grid gap-3 rounded-xl border bg-card px-4 py-3 shadow-soft">
	<div class="flex min-w-0 items-start gap-3">
		<a href={back} aria-label={t('apps.title')} title={t('apps.title')} class="mt-1 inline-flex size-9 shrink-0 items-center justify-center rounded-lg border text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<div class="flex min-w-0 flex-1 flex-wrap items-start gap-x-8 gap-y-2">
			<div class="min-w-0">
				<div class="text-xs text-muted-foreground">{t('case.head.application')}</div>
				<h1 class="font-mono text-lg leading-tight font-semibold break-all"><bdi>{s.applicationNumber}</bdi></h1>
				<div class="text-xs text-muted-foreground"><bdi>{s.productCode} v{s.productVersion}</bdi></div>
			</div>
			<dl class="contents">
				<div><dt class="text-xs text-muted-foreground">{t('apps.type')}</dt><dd><Badge variant={renews ? 'default' : 'secondary'}>{t(renews ? 'apps.type.renewal' : 'apps.type.new')}</Badge></dd></div>
				<div><dt class="text-xs text-muted-foreground">{t('apps.status')}</dt><dd class="flex flex-wrap gap-1">{#each shownStatuses(s) as x (x)}<Badge variant={statusVariant(x) as never}>{status(x)}</Badge>{/each}</dd></div>
				{@render fact(t('case.head.received'), fmt.dateTime(s.receivedAt))}
				{#if d.decision}{@render fact(t('case.head.decided'), fmt.dateTime(d.decision.decidedAt))}
				{:else if s.decisionDueAt}{@render fact(t('case.head.decideBy'), s.decisionPausedAt ? t('case.head.clockStopped') : fmt.dateTime(s.decisionDueAt))}{/if}
				{#if s.claimedBy}<div><dt class="text-xs text-muted-foreground">{t('case.head.claimedBy')}</dt><dd title={s.claimant?.email ?? undefined}><Badge variant={mine ? 'success' : 'secondary'}>{mine ? t('case.head.you') : holder}</Badge></dd></div>{/if}
				{#if s.expedited || s.priority || d.submission?.stage === 'firstApproval'}
					<div>
						<dt class="text-xs text-muted-foreground">{t('case.head.marks')}</dt>
						<dd class="flex flex-wrap gap-1">
							{#if s.expedited}<Badge variant="warning">{t('case.expedited')}</Badge>{/if}
							{#if s.priority}<Badge variant="outline">{t('apps.priority')}</Badge>{/if}
							{#if d.submission?.stage === 'firstApproval'}<Badge variant="secondary">{t(d.submission.firstApprovalKind === 'home' ? 'case.stage.home' : 'case.stage.primary')}</Badge>{/if}
						</dd>
					</div>
				{/if}
			</dl>
		</div>
	</div>

	<ol aria-label={t('case.steps')} class="relative flex min-w-0 items-center gap-1 overflow-x-auto border-t pt-3">
		{#each steps as step (step.name)}
			<li class="flex min-w-19 flex-1 flex-col items-center gap-1 text-center text-xs" aria-current={step.state === 'current' ? 'step' : undefined}>
				<span aria-hidden="true" class={['flex size-7 items-center justify-center rounded-full border-2', step.state === 'done' && 'border-success bg-success text-white dark:text-black', step.state === 'attention' && 'border-warning bg-warning-subtle text-warning', step.state === 'current' && 'border-primary text-primary', step.state === 'next' && 'border-border text-muted-foreground']}>
					{#if step.state === 'done'}<Check class="size-4" />{:else if step.state === 'attention'}<TriangleAlert class="size-3.5" />{:else if step.name === 'review'}<UserRound class="size-3.5" />{:else if step.name === 'card'}<CreditCard class="size-3.5" />{/if}
				</span>
				{#if step.name === 'rules' && step.state === 'attention' && toReview.length}
					<a href={`#${toReview[0].id}`} class="font-medium text-primary underline-offset-2 hover:underline">{t('case.step.rulesReview', { count: toReview.length })}</a>
				{:else}
					<span class={[step.state === 'current' ? 'font-semibold' : step.state === 'next' && 'text-muted-foreground']}>{step.name === 'closed' ? status(s.status) : t(`case.step.${step.name}`)}</span>
				{/if}
				<span class="sr-only">{t(`case.step.state.${step.state}`)}</span>
			</li>
		{/each}
	</ol>
</header>
