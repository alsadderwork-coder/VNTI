<script lang="ts">
	import { enhance } from '$app/forms';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Network, Plus, Copy, KeyRound, CheckCheck, CirclePause, RotateCcw, Pencil } from '@lucide/svelte';
	import Card from '@vnti/ui/card.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import CodeChip from '@vnti/ui/code-chip.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { IntegrationClient } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');
	let editing = $state<IntegrationClient | null>(null);
	let open = $state(false);
	let secretOpen = $state(false);
	let suspendFor = $state<string | null>(null);

	function edit(c: IntegrationClient | null) {
		editing = c;
		open = true;
	}
	$effect(() => {
		if (form?.error) toast.error(form.error);
		else if (form?.done) toast.success(form.done);
		if (form?.secret) secretOpen = true;
	});
	const variant = (s: string) => (s === 'Active' ? 'success' : s === 'Pending' ? 'warning' : 'destructive');
</script>

<div class="grid gap-6">
	<PageHeader title={t('nav.integrationClients')} subtitle={t('ic.description')} icon={Network}>
		{#snippet actions()}<Button size="sm" onclick={() => edit(null)}><Plus class="size-4" />{t('ic.new')}</Button>{/snippet}
	</PageHeader>
	<Alert>{t('ic.lead')}</Alert>
	{#if !data.clients.length}<EmptyState icon={Network} title={t('ic.empty')} />{/if}
	<div class="grid gap-4 stagger xl:grid-cols-2">
		{#each data.clients as c (c.id)}
			<Card class="gap-3 p-5">
				<div class="flex flex-wrap items-center gap-2">
					<span class="font-semibold">{c.name}</span>
					<Badge variant={variant(c.status)}>{status(c.status)}</Badge>
					<span class="ms-auto"><CodeChip value={c.clientId} /></span>
				</div>
				{#if c.description}<p class="text-sm text-muted-foreground">{c.description}</p>{/if}
				<div class="grid gap-2 text-xs sm:grid-cols-2">
					<div>
						<div class="mb-1 font-medium text-muted-foreground">{t('ic.scopes')}</div>
						<div class="flex flex-wrap gap-1">{#each c.scopes as s (s)}{@const d = data.scopes.find((x) => x.code === s)}<Badge variant="secondary">{d ? (ar ? d.ar : d.en) : s}</Badge>{/each}</div>
					</div>
					<div>
						<div class="mb-1 font-medium text-muted-foreground">{t('ic.networks')}</div>
						<div class="flex flex-wrap gap-1">{#each c.networks as n (n)}<code class="rounded bg-muted px-1.5 py-0.5">{n}</code>{/each}</div>
					</div>
				</div>
				<div class="text-xs text-muted-foreground">
					{t('ic.created', { who: c.createdBy, when: f.dateTime(c.createdAt) })}
					{#if c.approvedBy} · {t('ic.approved', { who: c.approvedBy, when: f.dateTime(c.approvedAt) })}{/if}
					{#if c.lastUsedAt} · {t('ic.lastUsed', { when: f.dateTime(c.lastUsedAt), from: c.lastUsedFrom ?? '?' })}{/if}
				</div>
				<div class="flex flex-wrap gap-2">
					<Button size="sm" variant="outline" onclick={() => edit(c)}><Pencil class="size-3.5" />{t('ic.edit')}</Button>
					{#if c.status === 'Pending'}
						{#if c.createdBy === data.me}<span class="self-center text-xs text-muted-foreground">{t('ic.waiting')}</span>{:else}<form method="POST" action="?/approve" use:enhance><input type="hidden" name="id" value={c.id} /><Button size="sm" type="submit"><CheckCheck class="size-3.5" />{t('prod.approve')}</Button></form>{/if}
					{:else if c.status === 'Active'}
						<Button size="sm" variant="outline" onclick={() => (suspendFor = c.id)}><CirclePause class="size-3.5" />{t('ic.suspend')}</Button>
						<form method="POST" action="?/rotate" use:enhance><input type="hidden" name="id" value={c.id} /><Button size="sm" variant="outline" type="submit"><KeyRound class="size-3.5" />{t('ic.rotate')}</Button></form>
					{:else}
						<form method="POST" action="?/reinstate" use:enhance><input type="hidden" name="id" value={c.id} /><Button size="sm" variant="outline" type="submit"><RotateCcw class="size-3.5" />{t('ic.reinstate')}</Button></form>
					{/if}
				</div>
			</Card>
		{/each}
	</div>
</div>

<Dialog bind:open title={editing ? t('ic.edit') : t('ic.new')} description={editing ? t('ic.editHelp') : t('ic.newHelp')}>
	<form method="POST" action="?/save" class="grid gap-3" use:enhance={() => async ({ update }) => { open = false; await update(); }}>
		<input type="hidden" name="id" value={editing?.id ?? ''} />
		<label class="grid gap-1 text-xs font-medium">{t('case.name')}<input name="name" required maxlength="100" class="h-9 rounded-md border bg-background px-2 text-sm" value={editing?.name ?? ''} /></label>
		<label class="grid gap-1 text-xs font-medium">{t('des.description')}<input name="description" maxlength="500" class="h-9 rounded-md border bg-background px-2 text-sm" value={editing?.description ?? ''} /></label>
		<fieldset class="grid gap-1.5 text-sm">
			<legend class="mb-1 text-xs font-medium">{t('ic.scopes')}</legend>
			{#each data.scopes as s (s.code)}<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={s.code} checked={editing?.scopes.includes(s.code)} />{ar ? s.ar : s.en}<code class="ms-auto text-[10px] text-muted-foreground">{s.code}</code></label>{/each}
		</fieldset>
		<label class="grid gap-1 text-xs font-medium">{t('ic.networks')}
			<textarea name="networks" required class="min-h-20 rounded-md border bg-background p-2 font-mono text-sm" placeholder="203.0.113.0/24&#10;198.51.100.7">{editing?.networks.join('\n') ?? ''}</textarea>
			<span class="font-normal text-muted-foreground">{t('ic.networksHelp')}</span>
		</label>
		<Button type="submit">{t('prod.save')}</Button>
	</form>
</Dialog>

<Dialog bind:open={secretOpen} title={t('ic.secretTitle')} description={t('ic.secretHelp')}>
	{#if form?.secret}
		<div class="grid gap-2">
			<div class="text-xs font-medium">{t('ic.clientId')}</div>
			<CodeChip value={form.clientId ?? ''} />
			<div class="text-xs font-medium">{t('ic.secret')}</div>
			<div class="flex items-center gap-2 rounded-lg border bg-muted p-2 font-mono text-xs break-all">
				{form.secret}
				<button type="button" class="ms-auto shrink-0" aria-label={t('ic.copy')} onclick={() => navigator.clipboard.writeText(form?.secret ?? '').then(() => toast.success(t('ic.copied')))}><Copy class="size-4" /></button>
			</div>
		</div>
	{/if}
</Dialog>

<Dialog bind:open={() => suspendFor !== null, (v) => !v && (suspendFor = null)} title={t('ic.suspend')}>
	<form method="POST" action="?/suspend" class="grid gap-3" use:enhance={() => async ({ update }) => { suspendFor = null; await update(); }}>
		<input type="hidden" name="id" value={suspendFor ?? ''} />
		<textarea name="reason" required minlength="3" class="min-h-20 rounded-md border bg-background p-2 text-sm" placeholder={t('common.reason')}></textarea>
		<Button type="submit" variant="destructive">{t('ic.suspend')}</Button>
	</form>
</Dialog>
