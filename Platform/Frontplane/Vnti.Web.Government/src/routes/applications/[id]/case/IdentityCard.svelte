<script lang="ts">
	import { ScanFace } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import More from './More.svelte';
	import Row from './Row.svelte';

	let { d, checks, checkName, class: className }: { d: CaseDetail; checks: CaseDetail['checks']; checkName: (kind: string) => string; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const evidence = $derived(d.package?.evidence ?? []);
	// Face match and live person stand under the two photos of the applicant; how they were done is here with the rest.
	const shown = $derived(evidence.filter((e) => e.kind !== 'FaceMatch' && e.kind !== 'Liveness'));
	const variant = (outcome: string) => (outcome === 'Passed' ? 'success' : outcome === 'Failed' ? 'destructive' : 'warning');
</script>

<CaseCard id="identity" icon={ScanFace} title={t('case.identity')} description={t('case.evidence.description')} class={className}>
	{#if shown.length}
		<ul>
			{#each shown as e (e.kind + e.observedAt)}
				<Row title={status(e.kind)} note={[e.provider, e.confidence !== null ? t('case.confidence', { value: e.confidence.toFixed(2) }) : ''].filter(Boolean).join(', ')}><Badge variant={variant(e.outcome)}>{status(e.outcome)}</Badge></Row>
			{/each}
		</ul>
	{/if}
	{#if evidence.length}
		<More label={t('case.identity.how')}>
			{#each evidence as e (e.kind + e.observedAt)}
				<div>
					<div class="font-medium text-foreground">{status(e.kind)}, {fmt.dateTime(e.observedAt)}</div>
					<div>{[e.method, e.modality, e.quality != null ? t('case.identity.quality', { value: e.quality }) : '', e.assuranceLevel != null ? t('case.identity.assurance', { value: e.assuranceLevel }) : '', e.processingLocation ? t('case.identity.where', { place: e.processingLocation }) : ''].filter(Boolean).join(', ') || t('case.identity.noDetail')}</div>
				</div>
			{/each}
		</More>
	{/if}
	{#if checks.length}
		<div class={[evidence.length && 'border-t pt-3']}>
			<h3 class="mb-2 text-xs font-semibold text-muted-foreground">{t('case.identity.country')}</h3>
			<ul>
				{#each checks as c (c.checkKind)}
					<Row title={checkName(c.checkKind)} note={[c.detail, c.provider !== 'node' ? c.provider : '', c.reference, fmt.dateTime(c.completedAt)].filter(Boolean).join(', ')}><Badge variant={c.status === 'Unavailable' ? 'warning' : (statusVariant(c.resultCode) as never)}>{c.status === 'Unavailable' ? status('Unavailable') : status(c.resultCode)}</Badge></Row>
				{/each}
			</ul>
		</div>
	{/if}
</CaseCard>
