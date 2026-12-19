<script lang="ts">
	import { FileCheck2, FlaskConical, Plus, Scale } from '@lucide/svelte';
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
	import Dialog from '@vnti/ui/dialog.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	// OP item 31: a guided form for a new service; content, fees and the workflow are then edited on their own pages.
	let creating = $state(false);
	$effect(() => {
		if (form && 'creating' in form && form.creating) creating = true;
	});
	let entries = $state<'multiple' | 'single' | 'limited'>('multiple');
	let paid = $state(true);
	const published = $derived(data.products.filter((p) => p.status === 'Published'));
	const currency = $derived.by(() => {
		try {
			return (JSON.parse(published[0]?.definitionJson ?? '{}') as { currency?: string }).currency ?? '';
		} catch {
			return '';
		}
	});

	// Submit a draft, or return one to its author: the note is asked for in a dialog.
	let submitting = $state<ProductVersionView | null>(null);
	let returning = $state<ProductVersionView | null>(null);
	const versionOf = (p: ProductVersionView | null) => (p ? `${p.productCode} v${p.versionNumber}` : '');

</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.products')} subtitle={t('prod.description')} icon={FileCheck2}>
		{#snippet actions()}<Button size="sm" onclick={() => (creating = true)}><Plus class="size-4" />{t('svcNew.title')}</Button>{/snippet}
	</PageHeader>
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
								{#if p.status === 'Draft'}
									<Button size="sm" variant="outline" href={`/services/${p.id}`}>{t('prod.editDraft')}</Button>
									<Button size="sm" variant="outline" href={`/workflows/${p.id}`}>{t('nav.workflows')}</Button>
									<Button size="sm" onclick={() => (submitting = p)}>{t('prod.submit')}</Button>
								{:else if p.status === 'Published'}
									<form method="POST" action="?/newVersion"><input type="hidden" name="id" value={p.id} /><Button size="sm" variant="outline" type="submit">{t('prod.newVersion')}</Button></form>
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

</div>

<FormDialog bind:open={() => submitting !== null, (v) => !v && (submitting = null)} title={t('prod.submit')} description={versionOf(submitting)} action="?/publish" hidden={{ id: submitting?.id }} submitLabel={t('prod.submit')} cancelLabel={t('ui.cancel')}>
	<Label>{t('des.changeNote')}<Textarea name="changeNote" required minlength={3} maxlength={1000} rows={3} placeholder={t('des.changeNotePlaceholder')} /></Label>
</FormDialog>

<FormDialog bind:open={() => returning !== null, (v) => !v && (returning = null)} title={t('prod.return')} description={versionOf(returning)} action="?/return" hidden={{ id: returning?.id }} submitLabel={t('prod.return')} cancelLabel={t('ui.cancel')}>
	<Label>{t('common.reason')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>

<Dialog bind:open={creating} title={t('svcNew.title')} description={t('svcNew.help')} class="sm:max-w-2xl">
	<form method="POST" action="?/create" class="grid gap-4">
		<div class="grid gap-4 sm:grid-cols-2">
			<Label>{t('prod.code')} <span class="text-destructive">*</span><Input name="productCode" required pattern="[A-Za-z0-9][A-Za-z0-9-]{'{'}1,39{'}'}" placeholder="TT-STUDENT" /></Label>
			<Label>{t('case.name')} <span class="text-destructive">*</span><Input name="name" required maxlength={120} /></Label>
		</div>
		<Label>{t('svcNew.description')}<Input name="description" maxlength={500} /></Label>
		<Label>
			{t('svcNew.from')}
			<select name="from" class={inputClass}>
				<option value="">{t('svcNew.fromBlank')}</option>
				{#each published as p (p.id)}<option value={p.id}>{p.name} ({p.productCode} v{p.versionNumber})</option>{/each}
			</select>
			<span class="font-normal text-muted-foreground">{t('svcNew.fromHelp')}</span>
		</Label>
		<div class="grid gap-4 sm:grid-cols-3">
			<Label>{t('svcNew.validity')} <span class="text-destructive">*</span><Input name="validityDays" type="number" min={1} max={3650} required value="365" /></Label>
			<Label>{t('svcNew.maxStay')} <span class="text-destructive">*</span><Input name="maxStayDays" type="number" min={1} max={365} required value="90" /></Label>
			<Label>
				{t('svcNew.entries')}
				<select name="entries" class={inputClass} bind:value={entries}>
					<option value="multiple">{t('svcNew.entries.multiple')}</option>
					<option value="single">{t('svcNew.entries.single')}</option>
					<option value="limited">{t('svcNew.entries.limited')}</option>
				</select>
			</Label>
		</div>
		{#if entries === 'limited'}<Label>{t('svcNew.maxEntries')}<Input name="maxEntries" type="number" min={2} max={999} required value="2" /></Label>{/if}
		<label class="flex items-center gap-2 text-sm"><input type="checkbox" name="paymentRequired" bind:checked={paid} class="size-4" />{t('svcNew.paid')}</label>
		{#if paid}
			<div class="grid gap-4 sm:grid-cols-2">
				<Label>{t('svcNew.fee')}<Input name="feeAmount" type="number" min={0} step="0.01" value="0" /></Label>
				<Label>{t('svcNew.currency')} <span class="text-destructive">*</span><Input name="currency" required pattern="[A-Za-z]{'{'}3{'}'}" value={currency} /></Label>
			</div>
			<span class="text-xs text-muted-foreground">{t('svcNew.feeHelp')}</span>
		{:else}
			<input type="hidden" name="currency" value={currency || 'USD'} />
		{/if}
		<Label>
			{t('svcNew.firstApproval')}
			<select name="firstApproval" class={inputClass}>
				<option value="none">{t('svcNew.firstApproval.none')}</option>
				<option value="accepted">{t('svcNew.firstApproval.accepted')}</option>
				<option value="required">{t('svcNew.firstApproval.required')}</option>
			</select>
		</Label>
		<div class="flex flex-wrap justify-end gap-2"><Button type="button" variant="outline" onclick={() => (creating = false)}>{t('ui.cancel')}</Button><Button type="submit">{t('svcNew.create')}</Button></div>
	</form>
</Dialog>
