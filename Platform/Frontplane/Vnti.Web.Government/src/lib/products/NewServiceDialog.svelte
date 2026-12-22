<script lang="ts">
	// OP item 31: the guided set-up form; on the Pre-clearance page since 22 Dec 2026, used while the country has no service.
	import Dialog from '@vnti/ui/dialog.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import type { ProductVersionView } from '#lib/types.js';

	let { open = $bindable(false), products, t }: { open?: boolean; products: ProductVersionView[]; t: (key: string, params?: Record<string, string | number>) => string } = $props();
	let entries = $state<'multiple' | 'single' | 'limited'>('multiple');
	let paid = $state(true);
	const published = $derived(products.filter((p) => p.status === 'Published'));
	const currency = $derived.by(() => {
		try {
			return (JSON.parse(published[0]?.definitionJson ?? '{}') as { currency?: string }).currency ?? '';
		} catch {
			return '';
		}
	});
</script>

<Dialog bind:open title={t('svcNew.title')} description={t('svcNew.help')} class="sm:max-w-2xl">
	<form method="POST" action="/preclearance?/create" class="grid gap-4">
		<div class="grid gap-4 sm:grid-cols-2">
			<Label>{t('prod.code')} <span class="text-destructive">*</span><Input name="productCode" required pattern="[A-Za-z0-9][A-Za-z0-9-]{'{'}1,39{'}'}" placeholder="TT-PRECLEARANCE" /></Label>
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
		<div class="flex flex-wrap justify-end gap-2"><Button type="button" variant="outline" onclick={() => (open = false)}>{t('ui.cancel')}</Button><Button type="submit">{t('svcNew.create')}</Button></div>
	</form>
</Dialog>
