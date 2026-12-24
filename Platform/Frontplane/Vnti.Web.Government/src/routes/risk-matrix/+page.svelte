<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Gauge, FlaskConical, Save, ArrowUpRight } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import RiskMatrixEditor, { emptyRisk, normaliseRisk, tone, type RiskLevel, type RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
	import type { ConditionGroup } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { RiskTestResult } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');

	// The draft being edited, or the matrix in force as the start of a new draft.
	const base = $derived(data.draft ?? data.active);
	let matrix = $state<RiskMatrix>(emptyRisk());
	$effect.pre(() => {
		matrix = base?.body.risk ? normaliseRisk(base.body.risk) : emptyRisk();
	});

	// Live test: one value per fact the criteria read.
	function fieldsOf(group: ConditionGroup | undefined, into: Set<string>) {
		for (const r of group?.rules ?? []) into.add(r.field);
		for (const g of group?.groups ?? []) fieldsOf(g, into);
		return into;
	}
	const used = $derived([...matrix.criteria.reduce((acc, c) => fieldsOf(c.when, acc), new Set<string>())].filter(Boolean).sort());
	const factOf = (field: string) => data.catalogue?.facts.find((f) => f.field === field);
	let sample = $state<Record<string, string>>({});
	let tested = $state<RiskTestResult | null>(null);

	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form && 'done' in form && form.done) toast.success(form.done);
		if (form && 'tested' in form && form.tested) tested = form.tested as RiskTestResult;
	});
	const highlight = $derived(tested?.result ? { likelihood: tested.result.likelihood, severity: tested.result.severity } : null);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.riskMatrix')} subtitle={t('rm.subtitle')} icon={Gauge}>
		{#snippet badges()}
			{#if data.draft}<Badge variant="secondary">{t('rm.editingDraft', { version: data.draft.versionNumber })}</Badge>
			{:else if data.active}<Badge variant="outline">{t('rm.fromActive', { version: data.active.versionNumber })}</Badge>{/if}
		{/snippet}
	</PageHeader>

	<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
		<Card class="p-4 sm:p-4">
			{#if data.catalogue}
				<RiskMatrixEditor bind:matrix facts={data.catalogue.facts} operators={data.catalogue.operators} locale={ar ? 'ar' : 'en'} {t} {highlight} />
			{:else}
				<p class="text-sm text-muted-foreground">{t('rm.noCatalogue')}</p>
			{/if}
		</Card>

		<div class="grid content-start gap-4 xl:sticky xl:top-20">
			<!-- Save into a settings draft; a second administrator activates it on Country settings. -->
			<Card class="grid gap-3 p-4">
				<h2 class="flex items-center gap-2 font-semibold"><Save class="size-4 text-primary" />{t('rm.save')}</h2>
				<p class="text-sm text-muted-foreground">{data.draft ? t('rm.saveDraftHelp', { version: data.draft.versionNumber }) : t('rm.saveNewHelp')}</p>
				<form method="POST" action="?/save" use:enhance={() => async ({ update }) => update({ reset: false })}>
					<input type="hidden" name="riskJson" value={JSON.stringify(matrix)} />
					<input type="hidden" name="draftId" value={data.draft?.id ?? ''} />
					<Button type="submit" class="w-full">{t('rm.saveButton')}</Button>
				</form>
				<a href="/settings" class="inline-flex items-center gap-1 text-sm text-primary hover:underline">{t('rm.toSettings')}<ArrowUpRight class="size-3.5" /></a>
			</Card>

			<!-- Live test against sample facts, without saving. -->
			<Card class="grid gap-3 p-4">
				<h2 class="flex items-center gap-2 font-semibold"><FlaskConical class="size-4 text-primary" />{t('rm.test')}</h2>
				<p class="text-sm text-muted-foreground">{t('rm.testHelp')}</p>
				<form method="POST" action="?/test" class="grid gap-2" use:enhance={() => async ({ update }) => update({ reset: false })}>
					<input type="hidden" name="riskJson" value={JSON.stringify(matrix)} />
					<input type="hidden" name="factsJson" value={JSON.stringify(sample)} />
					{#each used as field (field)}
						{@const fact = factOf(field)}
						<label class="grid gap-1 text-xs">
							<span class="text-muted-foreground">{fact ? (ar ? fact.name.ar : fact.name.en) : field} <code class="text-[10px]">{field}</code></span>
							{#if fact?.type === 'boolean'}
								<select class={inputClass} bind:value={sample[field]}><option value=""></option><option value="true">true</option><option value="false">false</option></select>
							{:else if fact?.values?.length}
								<select class={inputClass} bind:value={sample[field]}><option value=""></option>{#each fact.values as v (v)}<option value={v}>{v}</option>{/each}</select>
							{:else}
								<input class={inputClass} bind:value={sample[field]} />
							{/if}
						</label>
					{:else}
						<p class="text-xs text-muted-foreground">{t('rm.noFields')}</p>
					{/each}
					<Button type="submit" variant="outline">{t('rm.run')}</Button>
				</form>
				{#if tested}
					{#if tested.problems.length}
						<ul class="grid gap-1 text-xs text-destructive">{#each tested.problems as p (p)}<li>{p}</li>{/each}</ul>
					{:else if tested.result}
						{@const lv = tested.result.level as RiskLevel}
						<div class="grid gap-2 rounded-lg border p-3">
							<div class="flex items-center justify-between">
								<span class="rounded-md px-2 py-1 text-sm font-semibold ring-1 ring-inset {tone[lv]}">{t(`risk.level.${lv}`)}</span>
								<span class="text-sm text-muted-foreground">{t('risk.likelihood')} {tested.result.likelihood} × {t('risk.severity')} {tested.result.severity}</span>
							</div>
							{#each tested.result.matched as m (m.id)}
								<div class="text-xs"><span class="font-medium">{m.name}</span><span class="text-muted-foreground"> · {m.explanation}</span></div>
							{:else}
								<p class="text-xs text-muted-foreground">{t('rm.noneMatched')}</p>
							{/each}
						</div>
					{/if}
				{/if}
			</Card>
		</div>
	</div>
</div>
