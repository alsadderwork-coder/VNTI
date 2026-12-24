<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Gauge, FlaskConical, Save, Send, CheckCheck, Undo2, Copy, ArrowLeft, Trash2 } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import RiskMatrixEditor, { emptyRisk, normaliseRisk, tone, type RiskLevel, type RiskMatrix } from '#lib/settings/RiskMatrixEditor.svelte';
	import type { ConditionGroup } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { RiskTestResult } from '../../risk-matrix/+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');

	const v = $derived(data.version);
	const isNew = $derived(!v);
	const editable = $derived(!v || v.status === 'Draft');
	let matrix = $state<RiskMatrix>(emptyRisk());
	let code = $state('');
	let nameEn = $state('');
	let nameAr = $state('');
	let description = $state('');
	$effect.pre(() => {
		matrix = v ? normaliseRisk(v.body.matrix) : emptyRisk();
		nameEn = v?.body.name.en ?? '';
		nameAr = v?.body.name.ar ?? '';
		description = v?.body.description ?? '';
	});

	function fieldsOf(group: ConditionGroup | undefined, into: Set<string>) {
		for (const r of group?.rules ?? []) into.add(r.field);
		for (const g of group?.groups ?? []) fieldsOf(g, into);
		return into;
	}
	const used = $derived([...matrix.criteria.reduce((acc, c) => fieldsOf(c.when, acc), new Set<string>())].filter(Boolean).sort());
	const factOf = (field: string) => data.catalogue?.facts.find((x) => x.field === field);
	let sample = $state<Record<string, string>>({});
	let tested = $state<RiskTestResult | null>(null);
	let note = $state('');

	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form && 'done' in form && form.done) toast.success(form.done);
		if (form && 'tested' in form && form.tested) tested = form.tested as RiskTestResult;
	});
	const highlight = $derived(tested?.result ? { likelihood: tested.result.likelihood, severity: tested.result.severity } : null);
	const keep = () => async ({ update }: { update: (o?: { reset?: boolean }) => Promise<void> }) => update({ reset: false });
</script>

{#snippet hidden()}
	<input type="hidden" name="riskJson" value={JSON.stringify(matrix)} />
	<input type="hidden" name="nameEn" value={nameEn} />
	<input type="hidden" name="nameAr" value={nameAr} />
	<input type="hidden" name="description" value={description} />
	<input type="hidden" name="code" value={code} />
{/snippet}

<div class="grid gap-4">
	<PageHeader title={isNew ? t('rml.new') : `${v!.body.name[ar ? 'ar' : 'en'] || v!.code}`} subtitle={t('rml.editorSubtitle')} icon={Gauge}>
		{#snippet badges()}
			{#if v}<Badge variant="outline"><span dir="ltr">{v.code} v{v.versionNumber}</span></Badge><Badge variant="secondary">{t(`status.${v.status}`)}</Badge>{/if}
		{/snippet}
		{#snippet actions()}<Button size="sm" variant="outline" href="/risk-matrices"><ArrowLeft class="size-4" />{t('nav.riskMatrices')}</Button>{/snippet}
	</PageHeader>

	<div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
		<div class="grid content-start gap-4">
			<Card class="grid gap-3 p-4 sm:grid-cols-2 sm:p-4">
				{#if isNew}
					<Label class="sm:col-span-2">
						{t('rml.code')}
						<input class="{inputClass} font-mono uppercase" dir="ltr" required maxlength="40" pattern="[A-Za-z][A-Za-z0-9\-]{'{1,39}'}" bind:value={code} placeholder="NON-MEMBER" />
						<span class="font-normal text-muted-foreground">{t('rml.codeHelp')}</span>
					</Label>
				{/if}
				<Label>{t('rml.nameEn')}<input class={inputClass} disabled={!editable} maxlength="120" bind:value={nameEn} /></Label>
				<Label>{t('rml.nameAr')}<input class={inputClass} dir="rtl" disabled={!editable} maxlength="120" bind:value={nameAr} /></Label>
				<Label class="sm:col-span-2">{t('rml.descriptionLabel')}<textarea class={textareaClass} disabled={!editable} maxlength="500" bind:value={description}></textarea></Label>
				{#if v?.changeNote}<p class="text-sm text-muted-foreground sm:col-span-2">{t('rml.changeNote')}: {v.changeNote}</p>{/if}
			</Card>
			<Card class="p-4 sm:p-4">
				{#if data.catalogue}
					{#if editable}
						<RiskMatrixEditor bind:matrix facts={data.catalogue.facts} operators={data.catalogue.operators} locale={ar ? 'ar' : 'en'} {t} {highlight} />
					{:else}
						<fieldset disabled class="pointer-events-none opacity-90"><RiskMatrixEditor bind:matrix facts={data.catalogue.facts} operators={data.catalogue.operators} locale={ar ? 'ar' : 'en'} {t} {highlight} /></fieldset>
					{/if}
				{:else}
					<p class="text-sm text-muted-foreground">{t('rm.noCatalogue')}</p>
				{/if}
			</Card>
		</div>

		<div class="grid content-start gap-4 xl:sticky xl:top-20">
			<Card class="grid gap-3 p-4">
				<h2 class="flex items-center gap-2 font-semibold"><Save class="size-4 text-primary" />{t('rml.lifecycle')}</h2>
				{#if editable}
					<p class="text-sm text-muted-foreground">{t('rml.saveHelp')}</p>
					<form method="POST" action="?/save" use:enhance={keep}>{@render hidden()}<Button type="submit" class="w-full">{t('rml.saveDraft')}</Button></form>
				{/if}
				{#if v?.status === 'Draft'}
					<form method="POST" action="?/submit" class="grid gap-2" use:enhance={keep}>
						<textarea name="note" class={textareaClass} required minlength="3" maxlength="1000" placeholder={t('rml.notePlaceholder')} bind:value={note}></textarea>
						<Button type="submit" variant="outline"><Send class="size-4" />{t('rml.submit')}</Button>
					</form>
					<form method="POST" action="?/remove" onsubmit={(e) => { if (!confirm(t('common.deleteDraftConfirm'))) e.preventDefault(); }}>
						<Button type="submit" variant="ghost" class="w-full text-destructive"><Trash2 class="size-4" />{t('common.deleteDraft')}</Button>
					</form>
				{:else if v?.status === 'AwaitingApproval'}
					<p class="text-sm text-muted-foreground">{t('rml.awaiting', { by: v.submittedBy ?? '' })}</p>
					{#if v.submittedBy === data.me}
						<p class="text-sm text-amber-600 dark:text-amber-400">{t('rml.secondSupervisor')}</p>
					{:else}
						<form method="POST" action="?/approve" use:enhance={keep}><Button type="submit" class="w-full"><CheckCheck class="size-4" />{t('rml.publish')}</Button></form>
					{/if}
					<form method="POST" action="?/return" class="grid gap-2" use:enhance={keep}>
						<textarea name="note" class={textareaClass} required minlength="3" maxlength="1000" placeholder={t('rml.returnPlaceholder')}></textarea>
						<Button type="submit" variant="outline"><Undo2 class="size-4" />{t('rml.return')}</Button>
					</form>
				{:else if v?.status === 'Published'}
					<p class="text-sm text-muted-foreground">{t('rml.publishedBy', { by: v.publishedBy ?? '', when: v.publishedAt ? f.date(v.publishedAt) : '' })}</p>
					<form method="POST" action="?/newVersion" use:enhance><Button type="submit" variant="outline" class="w-full"><Copy class="size-4" />{t('rml.newVersion')}</Button></form>
				{/if}
			</Card>

			<Card class="grid gap-3 p-4">
				<h2 class="flex items-center gap-2 font-semibold"><FlaskConical class="size-4 text-primary" />{t('rm.test')}</h2>
				<p class="text-sm text-muted-foreground">{t('rm.testHelp')}</p>
				<form method="POST" action="?/test" class="grid gap-2" use:enhance={keep}>
					{@render hidden()}
					<input type="hidden" name="factsJson" value={JSON.stringify(sample)} />
					{#each used as field (field)}
						{@const fact = factOf(field)}
						<label class="grid gap-1 text-xs">
							<span class="text-muted-foreground">{fact ? (ar ? fact.name.ar : fact.name.en) : field} <code class="text-[10px]">{field}</code></span>
							{#if fact?.type === 'boolean'}
								<select class={inputClass} bind:value={sample[field]}><option value=""></option><option value="true">true</option><option value="false">false</option></select>
							{:else if fact?.values?.length}
								<select class={inputClass} bind:value={sample[field]}><option value=""></option>{#each fact.values as fv (fv)}<option value={fv}>{fv}</option>{/each}</select>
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
