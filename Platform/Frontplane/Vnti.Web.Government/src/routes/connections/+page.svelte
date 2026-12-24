<script lang="ts">
	import { Cable, Plus } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { WorkflowConnectionDetails } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	let adding = $state(false);
</script>

{#snippet details(d: WorkflowConnectionDetails)}
	<dl class="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[10rem_minmax(0,1fr)]">
		<dt class="text-muted-foreground">{t('con.baseUrl')}</dt><dd class="font-mono break-all" dir="ltr">{d.baseUrl}</dd>
		<dt class="text-muted-foreground">{t('con.allowedHost')}</dt><dd class="font-mono" dir="ltr">{d.allowedHost}</dd>
		<dt class="text-muted-foreground">{t('con.auth')}</dt>
		<dd dir="ltr">{d.authHeader ? `${d.authHeader}: ${d.authScheme ? `${d.authScheme} ` : ''}••••` : t('con.noAuth')}</dd>
		<dt class="text-muted-foreground">{t('con.timeout')}</dt><dd>{t('con.seconds', { n: d.timeoutSeconds })}</dd>
		<dt class="text-muted-foreground">{t('con.personalData')}</dt><dd>{d.personalData ? t('con.personalData.yes') : t('con.personalData.no')}</dd>
		{#if d.description}<dt class="text-muted-foreground">{t('con.description')}</dt><dd>{d.description}</dd>{/if}
	</dl>
{/snippet}

{#snippet editor(name: string | null, d: WorkflowConnectionDetails | null)}
	<form method="POST" action="?/propose" class="grid gap-3 sm:grid-cols-2">
		{#if name}
			<input type="hidden" name="name" value={name} />
		{:else}
			<Label>{t('con.name')}<span class="text-destructive">*</span><Input name="name" required pattern="[a-z][a-z0-9\-]{'{1,39}'}" placeholder="national-watchlist" class="font-mono" /><span class="text-xs font-normal text-muted-foreground">{t('con.nameHelp')}</span></Label>
		{/if}
		<Label class="sm:col-span-2">{t('con.baseUrl')}<span class="text-destructive">*</span><Input name="baseUrl" required type="url" dir="ltr" value={d?.baseUrl ?? ''} placeholder="https://register.example.gov/v1/" class="font-mono" /></Label>
		<Label>{t('con.allowedHost')}<Input name="allowedHost" dir="ltr" value={d?.allowedHost ?? ''} class="font-mono" /><span class="text-xs font-normal text-muted-foreground">{t('con.allowedHostHelp')}</span></Label>
		<Label>{t('con.timeout')}<Input name="timeoutSeconds" type="number" min="1" max="60" value={String(d?.timeoutSeconds ?? 10)} /></Label>
		<Label>{t('con.authHeader')}<Input name="authHeader" dir="ltr" value={d?.authHeader ?? ''} placeholder="X-Api-Key" class="font-mono" /></Label>
		<Label>{t('con.authScheme')}<Input name="authScheme" dir="ltr" value={d?.authScheme ?? ''} placeholder="Bearer" class="font-mono" /></Label>
		<Label class="sm:col-span-2">{t('con.secret')}<Input name="secret" type="password" autocomplete="new-password" maxlength={4096} /><span class="text-xs font-normal text-muted-foreground">{d?.secretConfigured ? t('con.secretKeep') : t('con.secretHelp')}</span></Label>
		{#if d?.secretConfigured}<label class="flex items-center gap-2 text-sm sm:col-span-2"><input type="checkbox" name="clearSecret" />{t('con.clearSecret')}</label>{/if}
		<label class="flex items-start gap-2 text-sm sm:col-span-2"><input type="checkbox" name="personalData" checked={d?.personalData ?? false} class="mt-1" /><span>{t('con.personalData.label')}<span class="block text-xs text-muted-foreground">{t('con.personalData.help')}</span></span></label>
		<Label class="sm:col-span-2">{t('con.descriptionLabel')}<Input name="description" maxlength={500} value={d?.description ?? ''} /></Label>
		<Label class="sm:col-span-2">{t('con.reason')}<span class="text-destructive">*</span><Input name="reason" required minlength={3} maxlength={1000} /></Label>
		<div class="sm:col-span-2"><Button type="submit">{t('con.propose')}</Button></div>
	</form>
{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('con.title')} subtitle={t('con.description.page')} icon={Cable}>
		{#snippet actions()}
			<Button size="sm" onclick={() => (adding = !adding)}><Plus class="size-4" />{t('con.add')}</Button>
		{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	{#if adding}
		<Card>
			<CardHeader><CardTitle>{t('con.add')}</CardTitle><CardDescription>{t('con.dualControl')}</CardDescription></CardHeader>
			<CardContent>{@render editor(null, null)}</CardContent>
		</Card>
	{/if}

	{#if !data.connections.length && !adding}
		<EmptyState title={t('con.empty')} description={t('con.dualControl')} />
	{/if}

	{#each data.connections as c (c.name)}
		<Card>
			<CardHeader>
				<CardTitle><span class="font-mono">{c.name}</span></CardTitle>
				<CardDescription>{t(c.source === 'deployment' ? 'con.source.deployment' : 'con.source.portal')}</CardDescription>
				{#snippet actions()}
					{#if c.current}<Badge variant={c.problem ? 'destructive' : 'success'}>{c.problem ? t('con.blocked') : t('con.ready')}</Badge>{/if}
					{#if c.current?.secretConfigured}<Badge variant="secondary">{t('con.secretSet')}</Badge>{/if}
					{#if c.pending}<Badge variant="warning">{t('con.awaiting')}</Badge>{/if}
				{/snippet}
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#if c.current}{@render details(c.current)}{:else}<p class="text-muted-foreground">{t('con.notYetInForce')}</p>{/if}
				{#if c.problem}<p class="text-xs text-destructive">{c.problem}</p>{/if}

				{#if c.pending}
					{@const p = c.pending}
					<div class="grid gap-2 rounded-lg border border-amber-500/40 bg-amber-500/5 p-4">
						<div class="font-medium">{p.removal ? t('con.pendingRemoval', { when: fmt.dateTime(p.proposedAt) }) : t('con.pending', { when: fmt.dateTime(p.proposedAt) })}</div>
						{#if !p.removal}{@render details(p.details)}{/if}
						{#if !p.removal && p.secretChanged}<div class="text-xs">{t(p.details.secretConfigured ? 'con.secretWillChange' : 'con.secretWillClear')}</div>{/if}
						<div class="text-muted-foreground">{p.reason}</div>
						{#if p.proposedBy === data.me}
							<div class="text-xs text-muted-foreground">{t('con.ownProposal')}</div>
							<form method="POST" action="?/decide"><input type="hidden" name="change" value={p.id} /><Button type="submit" name="approve" value="false" variant="outline" size="sm">{t('con.withdraw')}</Button></form>
						{:else}
							<form method="POST" action="?/decide" class="grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto_auto]">
								<input type="hidden" name="change" value={p.id} />
								<Label>{t('con.note')}<Input name="note" maxlength={1000} /></Label>
								<Button type="submit" name="approve" value="true">{t('con.apply')}</Button>
								<Button type="submit" name="approve" value="false" variant="outline">{t('con.reject')}</Button>
							</form>
						{/if}
					</div>
				{:else if c.source === 'portal'}
					<details>
						<summary class="cursor-pointer text-sm font-medium text-primary">{t('con.change')}</summary>
						<div class="mt-3">{@render editor(c.name, c.current)}</div>
					</details>
					{#if c.current}
						<details>
							<summary class="cursor-pointer text-sm font-medium text-destructive">{t('con.remove')}</summary>
							<form method="POST" action="?/remove" class="mt-3 grid items-end gap-3 sm:grid-cols-[minmax(0,1fr)_auto]">
								<input type="hidden" name="name" value={c.name} />
								<Label>{t('con.reason')}<span class="text-destructive">*</span><Input name="reason" required minlength={3} maxlength={1000} /></Label>
								<Button type="submit" variant="destructive">{t('con.proposeRemoval')}</Button>
							</form>
						</details>
					{/if}
				{:else}
					<p class="text-xs text-muted-foreground">{t('con.deploymentReadOnly')}</p>
				{/if}

				{#if c.history.length}
					<details>
						<summary class="cursor-pointer text-xs text-muted-foreground">{t('con.history')}</summary>
						<ul class="mt-1 grid gap-1 text-xs">
							{#each c.history as h (h.id)}
								<li>{fmt.dateTime(h.decidedAt)}: {t(`con.status.${h.status}`)}{h.removal ? ` (${t('con.removal')})` : ''}. {h.reason}{h.decisionNote ? ` (${h.decisionNote})` : ''}</li>
							{/each}
						</ul>
					</details>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>
