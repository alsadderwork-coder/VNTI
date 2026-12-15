<script lang="ts">
	import { untrack } from 'svelte';
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { ArrowLeft, Save, Send, CheckCheck, Undo2, Boxes } from '@lucide/svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import FlowDesigner from '#lib/designer/FlowDesigner.svelte';
	import type { Step } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, status } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');
	const block = $derived(data.block);
	const editable = $derived(block.status === 'Draft');
	let steps = $state<Step[]>(untrack(() => structuredClone(data.block.steps)));
	let name = $state(untrack(() => data.block.name));
	let description = $state(untrack(() => data.block.description ?? ''));
	let submitOpen = $state(false);
	let returnOpen = $state(false);

	async function save() {
		const response = await fetch(`/workflows/blocks/${block.id}/ops`, {
			method: 'POST',
			headers: { 'content-type': 'application/json' },
			body: JSON.stringify({ code: block.code, name, description: description || null, steps: $state.snapshot(steps) })
		});
		const result = await response.json();
		if (response.ok) toast.success(t('des.saved'));
		else toast.error(result.error);
	}
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(t('des.done'));
	});
</script>

<div class="grid gap-3">
	<div class="flex flex-wrap items-center gap-3 animate-enter">
		<a class={buttonClass('ghost', 'sm')} href="/workflows/blocks" aria-label={t('common.back')}><ArrowLeft class="size-4 rtl:rotate-180" /></a>
		<span class="brand-gradient flex size-9 items-center justify-center rounded-lg text-white"><Boxes class="size-4" /></span>
		<div class="grid">
			{#if editable}<input class="rounded-md bg-transparent text-lg font-semibold outline-none focus:ring-2 focus:ring-ring" bind:value={name} aria-label={t('case.name')} />{:else}<span class="text-lg font-semibold">{name}</span>{/if}
			<span class="text-xs text-muted-foreground"><code>{block.code}</code> v{block.versionNumber}</span>
		</div>
		<Badge variant={block.status === 'Published' ? 'success' : 'warning'}>{status(block.status)}</Badge>
		<div class="ms-auto flex gap-2">
			{#if editable}
				<Button size="sm" variant="outline" onclick={save}><Save class="size-4" />{t('prod.save')}</Button>
				<Button size="sm" onclick={() => (submitOpen = true)}><Send class="size-4" />{t('prod.submit')}</Button>
			{:else if block.status === 'AwaitingApproval' && block.submittedBy !== data.me}
				<form method="POST" action="?/approve" use:enhance><Button size="sm" type="submit"><CheckCheck class="size-4" />{t('prod.approve')}</Button></form>
				<Button size="sm" variant="outline" onclick={() => (returnOpen = true)}><Undo2 class="size-4" />{t('prod.return')}</Button>
			{:else if block.status === 'AwaitingApproval'}
				<span class="self-center text-xs text-muted-foreground">{t('prod.waiting')}</span>
			{/if}
		</div>
	</div>
	{#if editable}
		<input class="h-9 rounded-md border bg-background px-3 text-sm" placeholder={t('des.description')} bind:value={description} />
	{/if}
	<Alert>{t('blk.rules')}</Alert>
	{#if block.changeNote}<Alert title={t('des.changeNote')}>{block.changeNote}</Alert>{/if}
	<div class="h-[calc(100vh-17rem)] min-h-[30rem]">
		<FlowDesigner bind:steps catalogue={data.catalogue} connections={data.connections} readonly={!editable} mode="block" {locale} {t} />
	</div>
</div>

<Dialog bind:open={submitOpen} title={t('des.submitTitle')} description={t('blk.submitHelp')}>
	<form method="POST" action="?/submit" class="grid gap-3" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<textarea name="changeNote" required minlength="3" class="min-h-24 rounded-md border bg-background p-2 text-sm" placeholder={t('des.changeNotePlaceholder')}></textarea>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-3" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<textarea name="reason" required class="min-h-24 rounded-md border bg-background p-2 text-sm" placeholder={t('common.reason')}></textarea>
		<Button type="submit" variant="outline">{t('prod.return')}</Button>
	</form>
</Dialog>
