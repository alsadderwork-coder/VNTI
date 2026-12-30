<!-- ADR-092: after "Run the checks again", each check's new result beside the one before. A check that did not answer is "Not completed", never passed. -->
<script lang="ts">
	import { RotateCw } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';

	let { d, running, checkName }: { d: CaseDetail; running: boolean; checkName: (kind: string) => string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const again = $derived(d.workflowLog.filter((l) => l.outcome === 'checks run again').sort((a, b) => b.occurredAt.localeCompare(a.occurredAt))[0]);
	const elsewhere = ['payment', 'cardIssuance', 'requestInformation'];
	const lines = $derived.by(() => {
		if (!again) return [];
		const latest = (kind: string, from: (at: string) => boolean) => d.checks.filter((c) => c.checkKind === kind && from(c.completedAt)).sort((a, b) => b.completedAt.localeCompare(a.completedAt))[0];
		return [...new Set(d.checks.map((c) => c.checkKind))].filter((k) => !elsewhere.includes(k)).map((kind) => ({ kind, before: latest(kind, (at) => at < again.occurredAt), after: latest(kind, (at) => at >= again.occurredAt) })).filter((l) => l.after || running);
	});
</script>

{#snippet result(c: CaseDetail['checks'][number] | undefined, waiting: boolean)}
	{#if !c}<span class="text-xs text-muted-foreground">{waiting ? t('case.rerun.waiting') : '-'}</span>
	{:else if c.status === 'Unavailable'}<Badge variant="warning">{t('case.rerun.notCompleted')}</Badge>
	{:else}<Badge variant={statusVariant(c.resultCode) as never}>{status(c.resultCode)}</Badge>{/if}
{/snippet}

{#if again && lines.length}
	<CaseCard id="rerun" icon={RotateCw} title={t('case.rerun.title')} description={fmt.dateTime(again.occurredAt)}>
		<table class="w-full text-sm">
			<thead><tr class="text-start text-xs text-muted-foreground"><th class="pb-1 text-start font-medium">{t('case.rerun.check')}</th><th class="pb-1 text-start font-medium">{t('case.rerun.before')}</th><th class="pb-1 text-start font-medium">{t('case.rerun.now')}</th></tr></thead>
			<tbody>{#each lines as l (l.kind)}<tr class="border-t"><td class="py-2 pe-2 font-medium">{checkName(l.kind)}</td><td class="py-2 pe-2">{@render result(l.before, false)}</td><td class="py-2">{@render result(l.after, running)}</td></tr>{/each}</tbody>
		</table>
	</CaseCard>
{/if}
