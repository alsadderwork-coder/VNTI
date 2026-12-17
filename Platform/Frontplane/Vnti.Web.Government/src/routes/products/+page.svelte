<script lang="ts">
	import { FileCheck2, FlaskConical, PenLine, Scale } from '@lucide/svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { ProductVersionView } from '#lib/types.js';
	import WorkflowDesigner from '#lib/WorkflowDesigner.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	let editing = $state<{ id: string; productCode: string; name: string } | null>(null);
	// The definition text: the JSON view and the workflow designer edit the same document.
	let definition = $state('');
	$effect(() => {
		if (form?.definition) definition = form.definition;
	});

	// Submit a draft, or return one to its author: the note is asked for in a dialog.
	let submitting = $state<ProductVersionView | null>(null);
	let returning = $state<ProductVersionView | null>(null);
	const versionOf = (p: ProductVersionView | null) => (p ? `${p.productCode} v${p.versionNumber}` : '');

	const pretty = (json: string) => JSON.stringify(JSON.parse(json), null, 2);
	function edit(p: ProductVersionView) {
		editing = { id: p.status === 'Draft' ? p.id : '', productCode: p.productCode, name: p.name };
		definition = pretty(p.definitionJson);
	}
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.products')} subtitle={t('prod.description')} icon={FileCheck2} />
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.legalBasis}
		<Card>
			<CardHeader icon={Scale}>
				<CardTitle>{t('prod.legal.title')}</CardTitle>
				<CardDescription>{t('prod.legal.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#if data.legalBasis.goLiveProblems.length}
					<Alert variant="destructive" title={t('prod.legal.blocked')}>
						<ul class="list-disc ps-5">{#each data.legalBasis.goLiveProblems as p (p)}<li>{p}</li>{/each}</ul>
					</Alert>
				{:else}
					<Badge variant="success">{t('prod.legal.complete')}</Badge>
				{/if}
				<dl class="details-grid">
					<dt class="text-muted-foreground">{t('prod.legal.enrolment')}</dt><dd>{data.legalBasis.enrolment ?? '-'}</dd>
					<dt class="text-muted-foreground">{t('prod.legal.retention')}</dt><dd>{data.legalBasis.retention ?? '-'}</dd>
					<dt class="text-muted-foreground">{t('prod.legal.transfer')}</dt><dd>{data.legalBasis.crossBorderTransfer ?? '-'}</dd>
					{#each data.legalBasis.members as m (m)}
						<dt class="text-muted-foreground">{t('prod.legal.exchange', { country: m })}</dt><dd>{data.legalBasis.exchange[m] ?? '-'}</dd>
					{/each}
				</dl>
			</CardContent>
		</Card>
	{/if}

	<Table columns={[t('apps.product'), t('prod.version'), t('case.name'), t('apps.status'), t('prod.published'), { label: t('ui.actions'), actions: true }]}>
					{#each data.products as p (p.id)}
						<tr>
							<td class="font-mono">{p.productCode}</td>
							<td>{p.versionNumber}</td>
							<td>{p.name}</td>
							<td><Badge variant={p.status === 'Published' ? 'success' : p.status === 'Draft' || p.status === 'AwaitingApproval' ? 'warning' : 'secondary'}>{status(p.status)}</Badge></td>
							<td class="text-xs">{#if p.publishedAt}{when(p.publishedAt)} {p.publishedBy ?? ''}{/if}</td>
							<td class="actions"><div class="flex flex-wrap items-center gap-2">
								{#if p.status !== 'Retired'}
									<form method="POST" action="?/simulate"><input type="hidden" name="id" value={p.id} /><Button size="sm" variant="outline" type="submit">{t('prod.simulate')}</Button></form>
								{/if}
								<Button size="sm" variant="outline" onclick={() => edit(p)}>{p.status === 'Draft' ? t('prod.editDraft') : t('prod.newVersion')}</Button>
								{#if p.status === 'Draft'}
									<Button size="sm" variant="outline" href={`/workflows/${p.id}`}>{t('nav.workflows')}</Button>
									<Button size="sm" onclick={() => (submitting = p)}>{t('prod.submit')}</Button>
								{:else if p.status === 'AwaitingApproval'}
									{#if p.submittedBy === data.me}
										<span class="text-xs text-muted-foreground">{t('prod.waiting')}</span>
									{:else}
										<form method="POST" action="?/approve"><input type="hidden" name="id" value={p.id} /><Button size="sm" type="submit">{t('prod.approve')}</Button></form>
										<Button size="sm" variant="outline" onclick={() => (returning = p)}>{t('prod.return')}</Button>
									{/if}
								{/if}
							</div></td>
						</tr>
					{/each}
	</Table>

	{#if form?.simulation}
		{@const sim = form.simulation}
		<Card>
			<CardHeader icon={FlaskConical}>
				<CardTitle>{t('prod.sim.title', { product: sim.productCode, version: sim.versionNumber })}</CardTitle>
				<CardDescription>
					{t('prod.sim.synthetic')} {sim.comparedWithVersion ? t('prod.sim.compared', { version: sim.comparedWithVersion }) : t('prod.sim.noCompare')}
					{t('prod.sim.neverRefuses')}
				</CardDescription>
			</CardHeader>
			<CardContent>
				<Table columns={[t('prod.sim.case'), t('prod.sim.thisVersion'), ...(sim.comparedWithVersion ? [t('prod.published')] : []), t('prod.sim.notMet')]}>
						{#each sim.results as r (r.caseId)}
							<tr class={r.changed ? 'bg-warning/10' : ''}>
								<td><span>{r.description}</span>{#if r.changed}<Badge variant="warning" class="ms-2">{t('prod.sim.changed')}</Badge>{/if}</td>
								<td><Badge variant={r.route === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.route)}</Badge></td>
								{#if sim.comparedWithVersion}<td>{#if r.currentRoute}<Badge variant={r.currentRoute === 'AutoGrantEligible' ? 'success' : 'secondary'}>{status(r.currentRoute)}</Badge>{/if}</td>{/if}
								<td class="text-xs">
									{#each r.findings.filter((f) => f.outcome !== 'Satisfied') as f (f.ruleId)}
										<div><span class="font-mono">{f.ruleId}</span> {status(f.outcome)}: {f.explanation}</div>
									{/each}
								</td>
							</tr>
						{/each}
				</Table>
			</CardContent>
		</Card>
	{/if}

	{#if editing || form?.definition}
		<Card>
			<CardHeader icon={PenLine}>
				<CardTitle>{editing?.id ? t('prod.editDraft') : t('prod.newDraft')}</CardTitle>
				<CardDescription>{t('prod.editor.help')}</CardDescription>
			</CardHeader>
			<CardContent>
				<form method="POST" action="?/save" class="grid gap-4">
					<input type="hidden" name="id" value={editing?.id ?? ''} />
					<div class="grid gap-4 sm:grid-cols-2">
						<Label>{t('prod.code')}<Input name="productCode" required readonly={!!editing?.id} value={editing?.productCode ?? form?.productCode ?? ''} /></Label>
						<Label>{t('case.name')}<Input name="name" required value={editing?.name ?? form?.name ?? ''} /></Label>
					</div>
					<div class="grid gap-2">
						<h3 class="text-sm font-medium">{t('wf.title')}</h3>
						<WorkflowDesigner bind:definition {t} />
					</div>
					<details>
						<summary class="cursor-pointer text-sm font-medium">{t('prod.definition')}</summary>
						<Textarea name="definition" class="mt-2 h-96 font-mono text-xs" required bind:value={definition} />
					</details>
					<div class="flex flex-wrap gap-2"><Button type="submit">{t('prod.save')}</Button><Button type="button" variant="outline" onclick={() => (editing = null)}>{t('common.cancel')}</Button></div>
				</form>
			</CardContent>
		</Card>
	{/if}
</div>

<FormDialog bind:open={() => submitting !== null, (v) => !v && (submitting = null)} title={t('prod.submit')} description={versionOf(submitting)} action="?/publish" hidden={{ id: submitting?.id }} submitLabel={t('prod.submit')} cancelLabel={t('ui.cancel')}>
	<Label>{t('des.changeNote')}<Textarea name="changeNote" required minlength={3} maxlength={1000} rows={3} placeholder={t('des.changeNotePlaceholder')} /></Label>
</FormDialog>

<FormDialog bind:open={() => returning !== null, (v) => !v && (returning = null)} title={t('prod.return')} description={versionOf(returning)} action="?/return" hidden={{ id: returning?.id }} submitLabel={t('prod.return')} cancelLabel={t('ui.cancel')}>
	<Label>{t('common.reason')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
