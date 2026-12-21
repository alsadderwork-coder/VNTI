<script lang="ts">
	// ADR-033 R3: the node's legal-basis register; publication is blocked while it has problems.
	import { Scale } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import type { LegalBasisView } from '#lib/types.js';

	let { legalBasis, t }: { legalBasis: LegalBasisView | null; t: (key: string, params?: Record<string, string | number>) => string } = $props();
</script>

{#if legalBasis}
	<Card>
		<CardHeader icon={Scale}>
			<CardTitle>{t('prod.legal.title')}</CardTitle>
			<CardDescription>{t('prod.legal.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-3 text-sm">
			{#if legalBasis.goLiveProblems.length}
				<Alert variant="destructive" title={t('prod.legal.blocked')}>
					<ul class="list-disc ps-5">{#each legalBasis.goLiveProblems as p (p)}<li>{p}</li>{/each}</ul>
				</Alert>
			{:else}
				<Badge variant="success">{t('prod.legal.complete')}</Badge>
			{/if}
			<dl class="details-grid">
				<dt class="text-muted-foreground">{t('prod.legal.enrolment')}</dt><dd>{legalBasis.enrolment ?? '-'}</dd>
				<dt class="text-muted-foreground">{t('prod.legal.retention')}</dt><dd>{legalBasis.retention ?? '-'}</dd>
				<dt class="text-muted-foreground">{t('prod.legal.transfer')}</dt><dd>{legalBasis.crossBorderTransfer ?? '-'}</dd>
				{#each legalBasis.members as m (m)}
					<dt class="text-muted-foreground">{t('prod.legal.exchange', { country: m })}</dt><dd>{legalBasis.exchange[m] ?? '-'}</dd>
				{/each}
			</dl>
		</CardContent>
	</Card>
{/if}
