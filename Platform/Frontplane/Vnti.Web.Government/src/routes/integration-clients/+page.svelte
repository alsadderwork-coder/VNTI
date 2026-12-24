<script lang="ts">
	import { CheckCheck, CirclePause, Globe, KeyRound, Network, Pencil, Plus, RotateCcw, Server, TimerReset } from '@lucide/svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CodeChip from '@vnti/ui/code-chip.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FilterLinks from '@vnti/ui/filter-links.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import PermissionPicker from '#lib/PermissionPicker.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { IntegrationClient, PartnerCredential } from './+page.server.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status, country } = $derived(i18n(page.data.locale));
	const ar = $derived(page.data.locale === 'ar');

	// The form of a new or changed grant. Kept here, because the permissions on offer depend on who it is for.
	type Draft = { id: string; kind: 'country' | 'system'; member: string; name: string; description: string; scopes: string[]; networks: string; roles: string[]; accessFrom: string; accessUntil: string };
	const blank = (): Draft => ({ id: '', kind: 'country', member: '', name: '', description: '', scopes: [], networks: '', roles: [], accessFrom: '', accessUntil: '' });
	/** datetime-local wants local time without a zone. */
	const local = (iso?: string | null) => {
		if (!iso) return '';
		const d = new Date(iso);
		return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
	};
	const roleName = (code: string) => data.options.systemRoles?.find((r) => r.code === code)?.name ?? code;
	// The draft outlives the dialog: its fields are still bound while the dialog closes.
	let draft = $state<Draft>(blank());
	let editing = $state(false);
	let suspending = $state<IntegrationClient | null>(null);
	let renewing = $state<{ client: IntegrationClient; what: 'secret' | 'totp' } | null>(null);
	let entering = $state<PartnerCredential | null>(null);
	let removing = $state<PartnerCredential | null>(null);
	let issuedOpen = $state(false);
	$effect(() => {
		issuedOpen = !!form?.issued;
	});

	const modulesFor = (kind: Draft['kind']) => (kind === 'country' ? data.options.countryModules : data.options.systemModules);
	function show(next: Draft) {
		draft = next;
		editing = true;
	}
	const add = () => show({ ...blank(), kind: data.options.members.length ? 'country' : 'system' });
	const edit = (c: IntegrationClient) => show({ id: c.id, kind: c.memberCountry ? 'country' : 'system', member: c.memberCountry ?? '', name: c.name, description: c.description ?? '', scopes: [...c.scopes], networks: c.networks.join('\n'), roles: [...(c.roles ?? [])], accessFrom: local(c.accessFrom), accessUntil: local(c.accessUntil) });
	function setKind(kind: Draft['kind']) {
		if (draft.kind !== kind) draft = { ...draft, kind, member: '', name: '', scopes: [], roles: [] };
	}
	// The country's name is a good name for its grant; a name somebody typed stays.
	function setMember(code: string) {
		if (!draft.name || draft.name === country(draft.member)) draft.name = country(code);
		draft.member = code;
	}

	const variant = (s: string) => (s === 'Active' ? 'success' : s === 'Pending' ? 'warning' : 'destructive');
	/** A client's permissions under their modules, as the form shows them. */
	const granted = (c: IntegrationClient) =>
		modulesFor(c.memberCountry ? 'country' : 'system')
			.map((m) => ({ code: m.code, label: ar ? m.ar : m.en, permissions: m.permissions.filter((p) => c.scopes.includes(p.code)).map((p) => (ar ? p.ar : p.en)) }))
			.filter((m) => m.permissions.length);
	const danger = 'border-destructive/40 text-destructive hover:border-destructive hover:bg-destructive/5';
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.integrationClients')} subtitle={t('ic.description')} icon={Network}>
		{#snippet actions()}{#if !data.received}<Button onclick={add}><Plus />{t('ic.new')}</Button>{/if}{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<FilterLinks label={t('ui.filters')} items={[{ label: t('ic.given'), href: '/integration-clients', active: !data.received }, { label: t('ic.received'), href: '/integration-clients?view=received', active: data.received }]} />

	{#if data.received}
		<p class="text-sm text-pretty text-muted-foreground">{t('ic.received.lead')}</p>
		{#if data.partners.length}
			<Table columns={[t('ic.country'), t('ic.clientId'), t('ic.lastToken'), t('mov.state'), { label: t('ui.actions'), actions: true }]}>
				{#each data.partners as p (p.country)}
					<tr>
						<td><span class="font-medium">{country(p.country)}</span> <span class="text-xs text-muted-foreground" dir="ltr">{p.country}</span></td>
						<td>{#if p.clientId}<CodeChip value={p.clientId} copyLabel={t('ic.copy')} /><div class="mt-1 text-xs text-muted-foreground">{t('ic.saved', { when: f.dateTime(p.savedAt) })}</div>{:else}<span class="text-muted-foreground">{t('common.none')}</span>{/if}</td>
						<td>{#if p.lastTokenAt}{f.dateTime(p.lastTokenAt)}{:else}<span class="text-muted-foreground">{t('common.none')}</span>{/if}</td>
						<td>
							{#if !p.clientId}<Badge variant="outline">{t('ic.state.missing')}</Badge>
							{:else if p.lastProblem}<Badge variant="destructive">{t('ic.state.problem')}</Badge><div class="mt-1 max-w-80 text-xs break-words text-muted-foreground"><bdi>{p.lastProblem}</bdi> · {f.dateTime(p.lastProblemAt)}</div>
							{:else if p.lastTokenAt}<Badge variant="success">{t('ic.state.working')}</Badge>
							{:else}<Badge variant="warning">{t('ic.state.unused')}</Badge>{/if}
						</td>
						<td class="actions">
							<div class="flex flex-wrap gap-2">
								<Button size="sm" variant="outline" onclick={() => (entering = p)}>{p.clientId ? t('ic.replace') : t('ic.enter')}</Button>
								{#if p.clientId}<Button size="sm" variant="outline" class={danger} onclick={() => (removing = p)}>{t('ic.remove')}</Button>{/if}
							</div>
						</td>
					</tr>
				{/each}
			</Table>
		{:else}<EmptyState icon={Globe} title={t('ic.received.empty')} />{/if}
	{:else}
		<p class="text-sm text-pretty text-muted-foreground">{t('ic.lead')}</p>
		{#if !data.clients.length}<EmptyState icon={Network} title={t('ic.empty')} />{/if}
		<div class="grid gap-4 xl:grid-cols-2">
			{#each data.clients as c (c.id)}
				<Card>
					<CardHeader icon={c.memberCountry ? Globe : Server}>
						<CardTitle><span dir="auto">{c.name}</span></CardTitle>
						<CardDescription>{c.memberCountry ? `${t('ic.kind.country')} · ${country(c.memberCountry)}` : t('ic.kind.system')}</CardDescription>
						{#snippet actions()}<Badge variant={variant(c.status)}>{status(c.status)}</Badge>{/snippet}
					</CardHeader>
					<CardContent class="grid gap-4 text-sm">
						{#if c.description}<p class="text-muted-foreground"><bdi>{c.description}</bdi></p>{/if}
						{#if !c.hasTotpKey}<Alert variant="destructive">{t('ic.noTotp')}</Alert>{/if}
						<dl class="details-grid">
							<dt class="text-muted-foreground">{t('ic.clientId')}</dt><dd><CodeChip value={c.clientId} copyLabel={t('ic.copy')} /></dd>
							<dt class="text-muted-foreground">{t('ic.networks')}</dt>
							<dd class="flex flex-wrap gap-1">{#each c.networks as n (n)}<code class="rounded bg-muted px-1.5 py-0.5 text-xs" dir="ltr">{n}</code>{/each}</dd>
							{#if c.roles?.length}
								<dt class="text-muted-foreground">{t('ic.roles')}</dt>
								<dd class="flex flex-wrap gap-1">{#each c.roles as r (r)}<Badge variant="secondary">{roleName(r)}</Badge>{/each}</dd>
							{/if}
							{#if c.accessFrom || c.accessUntil}
								<dt class="text-muted-foreground">{t('ic.period')}</dt>
								<dd>{c.accessFrom ? f.dateTime(c.accessFrom) : t('ic.periodOpen')} <span class="inline-block rtl:rotate-180">→</span> {c.accessUntil ? f.dateTime(c.accessUntil) : t('ic.periodOpen')}</dd>
							{/if}
							<dt class="text-muted-foreground">{t('ic.secretSince')}</dt><dd>{f.dateTime(c.secretRotatedAt)}</dd>
							<dt class="text-muted-foreground">{t('ic.totpSince')}</dt><dd>{c.hasTotpKey ? f.dateTime(c.totpRotatedAt) : t('common.none')}</dd>
							<dt class="text-muted-foreground">{t('ic.lastUsed')}</dt>
							<dd>{#if c.lastUsedAt}{f.dateTime(c.lastUsedAt)} · <bdi>{c.lastUsedFrom ?? '?'}</bdi>{:else}{t('common.none')}{/if}</dd>
						</dl>
						<div class="grid gap-2">
							<div class="font-medium">{t('ic.scopes')}</div>
							{#each granted(c) as m (m.code)}
								<div class="grid gap-x-3 gap-y-0.5 sm:grid-cols-[9rem_1fr]"><span class="text-muted-foreground">{m.label}</span><ul class="grid gap-0.5">{#each m.permissions as p (p)}<li class="break-words">{p}</li>{/each}</ul></div>
							{/each}
						</div>
						<p class="text-xs break-words text-muted-foreground">
							{t('ic.created', { who: c.createdByName ?? c.createdBy, when: f.dateTime(c.createdAt) })}
							{#if c.approvedBy}<br />{t('ic.approved', { who: c.approvedByName ?? c.approvedBy, when: f.dateTime(c.approvedAt) })}{/if}
						</p>
						<div class="flex flex-wrap items-center gap-2 border-t pt-4">
							{#if c.status === 'Pending'}
								{#if c.changedBy === data.me}<span class="w-full text-xs text-muted-foreground">{t('ic.waiting')}</span>{:else}<form method="POST" action="?/approve" use:enhance><input type="hidden" name="id" value={c.id} /><Button size="sm" type="submit"><CheckCheck />{t('ic.approve')}</Button></form>{/if}
							{/if}
							<Button size="sm" variant="outline" onclick={() => edit(c)}><Pencil />{t('ic.edit')}</Button>
							<Button size="sm" variant="outline" onclick={() => (renewing = { client: c, what: 'secret' })}><KeyRound />{t('ic.rotate')}</Button>
							<Button size="sm" variant="outline" onclick={() => (renewing = { client: c, what: 'totp' })}><TimerReset />{t('ic.rotateTotp')}</Button>
							{#if c.status === 'Suspended'}
								<form method="POST" action="?/reinstate" use:enhance><input type="hidden" name="id" value={c.id} /><Button size="sm" variant="outline" type="submit"><RotateCcw />{t('ic.reinstate')}</Button></form>
							{:else}
								<Button size="sm" variant="outline" class={danger} onclick={() => (suspending = c)}><CirclePause />{t('ic.suspend')}</Button>
							{/if}
						</div>
					</CardContent>
				</Card>
			{/each}
		</div>
	{/if}
</div>

<FormDialog
	bind:open={editing}
	title={draft.id ? t('ic.edit') : t('ic.new')}
	description={draft.id ? t('ic.editHelp') : t('ic.newHelp')}
	action="?/save"
	hidden={{ id: draft.id }}
	submitLabel={t('common.save')}
	cancelLabel={t('ui.cancel')}
	class="max-w-2xl">
	{#if !draft.id}
		<fieldset>
			<legend class="mb-2 text-sm font-medium">{t('ic.kind')}</legend>
			<div class="grid gap-2 sm:grid-cols-2">
				{#each [{ kind: 'country', icon: Globe, label: t('ic.kind.country'), help: data.options.members.length ? t('ic.kind.country.help') : t('ic.noMembers') }, { kind: 'system', icon: Server, label: t('ic.kind.system'), help: t('ic.kind.system.help') }] as const as o (o.kind)}
					{@const Icon = o.icon}
					<label class="flex items-start gap-2.5 rounded-lg border p-3 text-sm has-checked:border-primary has-checked:bg-primary/5 has-disabled:opacity-60">
						<input type="radio" name="kind" value={o.kind} class="mt-0.5" checked={draft.kind === o.kind} disabled={o.kind === 'country' && !data.options.members.length} onchange={() => setKind(o.kind)} />
						<span class="min-w-0"><span class="flex items-center gap-1.5 font-medium"><Icon class="size-4 text-primary" />{o.label}</span><span class="mt-0.5 block text-xs text-muted-foreground">{o.help}</span></span>
					</label>
				{/each}
			</div>
		</fieldset>
		{#if draft.kind === 'country'}
			<Label>{t('ic.country')}
				<Select name="memberCountry" required value={draft.member} onchange={(e) => setMember(e.currentTarget.value)}>
					<option value="" disabled>{t('ic.chooseCountry')}</option>
					{#each data.options.members as code (code)}<option value={code}>{country(code)} ({code})</option>{/each}
				</Select>
			</Label>
		{/if}
	{/if}
	<div class="grid gap-4 sm:grid-cols-2">
		<Label>{t('case.name')}<Input name="name" required maxlength={100} bind:value={draft.name} dir="auto" autocomplete="off" /></Label>
		<Label>{t('des.description')}<Input name="description" maxlength={500} bind:value={draft.description} dir="auto" autocomplete="off" /></Label>
	</div>
	{#if draft.kind === 'system' && data.options.systemRoles?.length}
		<!-- ADR-055: roles as well as single permissions; the client gets what an outside system may hold of each role. -->
		<fieldset class="grid gap-2">
			<legend class="mb-1 text-sm font-medium">{t('ic.roles')}</legend>
			<div class="grid gap-2 sm:grid-cols-2">
				{#each data.options.systemRoles as r (r.code)}
					<label class="flex cursor-pointer items-start gap-2 rounded-lg border p-2.5 text-sm has-checked:border-primary has-checked:bg-primary/5">
						<input type="checkbox" name="role" value={r.code} class="mt-0.5" bind:group={draft.roles} />
						<span class="grid gap-0.5"><span class="font-medium">{r.name}</span><span class="text-xs text-muted-foreground" dir="ltr">{r.permissions.join(', ')}</span></span>
					</label>
				{/each}
			</div>
			<span class="text-xs text-muted-foreground">{t('ic.rolesHelp')}</span>
		</fieldset>
	{/if}
	<div class="grid gap-4 sm:grid-cols-2">
		<Label>{t('ic.accessFrom')}<Input type="datetime-local" name="accessFrom" bind:value={draft.accessFrom} /></Label>
		<Label>{t('ic.accessUntil')}<Input type="datetime-local" name="accessUntil" bind:value={draft.accessUntil} /></Label>
	</div>
	<fieldset>
		<legend class="mb-2 text-sm font-medium">{t('ic.scopes')}</legend>
		{#key draft.kind}<PermissionPicker name="scope" modules={modulesFor(draft.kind)} bind:selected={draft.scopes} startOpen={draft.kind === 'system'} />{/key}
	</fieldset>
	<Label>{t('ic.networks')}
		<Textarea name="networks" required rows={3} class="font-mono" dir="ltr" placeholder={'203.0.113.0/24\n198.51.100.7'} bind:value={draft.networks} />
		<span class="text-xs font-normal text-muted-foreground">{t('ic.networksHelp')}</span>
	</Label>
</FormDialog>

<FormDialog bind:open={() => suspending !== null, (v) => !v && (suspending = null)} title={t('ic.suspend')} description={suspending?.name} action="?/suspend" hidden={{ id: suspending?.id }} submitLabel={t('ic.suspend')} cancelLabel={t('ui.cancel')} variant="destructive">
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required minlength={3} rows={3} /></Label>
</FormDialog>

<FormDialog
	bind:open={() => renewing !== null, (v) => !v && (renewing = null)}
	title={renewing?.what === 'totp' ? t('ic.rotateTotp') : t('ic.rotate')}
	description={renewing?.what === 'totp' ? t('ic.rotateTotpHelp', { name: renewing?.client.name ?? '' }) : t('ic.rotateHelp', { name: renewing?.client.name ?? '' })}
	action={renewing?.what === 'totp' ? '?/rotateTotp' : '?/rotateSecret'}
	hidden={{ id: renewing?.client.id }}
	submitLabel={renewing?.what === 'totp' ? t('ic.rotateTotp') : t('ic.rotate')}
	cancelLabel={t('ui.cancel')} />

<FormDialog bind:open={() => entering !== null, (v) => !v && (entering = null)} title={t('ic.enterTitle', { country: country(entering?.country ?? '') })} description={t('ic.enterHelp')} action="?/savePartner" hidden={{ country: entering?.country }} submitLabel={t('common.save')} cancelLabel={t('ui.cancel')}>
	<Label>{t('ic.clientId')}<Input name="clientId" required maxlength={100} dir="ltr" class="font-mono" autocomplete="off" spellcheck={false} /></Label>
	<Label>{t('ic.secret')}<Input name="clientSecret" type="password" required maxlength={500} dir="ltr" autocomplete="new-password" /></Label>
	<Label>{t('ic.totpKey')}<Input name="totpKey" type="password" required maxlength={200} dir="ltr" autocomplete="new-password" /><span class="text-xs font-normal text-muted-foreground">{t('ic.totpKeyHelp')}</span></Label>
</FormDialog>

<FormDialog bind:open={() => removing !== null, (v) => !v && (removing = null)} title={t('ic.removeTitle', { country: country(removing?.country ?? '') })} description={t('ic.removeHelp', { country: country(removing?.country ?? '') })} action="?/removePartner" hidden={{ country: removing?.country }} submitLabel={t('ic.remove')} cancelLabel={t('ui.cancel')} variant="destructive" />

<Dialog bind:open={issuedOpen} title={t('ic.secretTitle')} description={t('ic.secretHelp')} closeLabel={t('ui.close')}>
	{#if form?.issued}
		<dl class="grid gap-3 text-sm">
			{#each [{ label: t('ic.clientId'), value: form.issued.clientId }, { label: t('ic.secret'), value: form.issued.secret }, { label: t('ic.totpKey'), value: form.issued.totpKey }] as item (item.label)}
				{#if item.value}<div class="grid gap-1"><dt class="font-medium">{item.label}</dt><dd><CodeChip value={item.value} copyLabel={t('ic.copy')} /></dd></div>{/if}
			{/each}
		</dl>
		{#if form.issued.secret && form.issued.totpKey}<Alert>{t('ic.secretShare')}</Alert>{/if}
		<div class="flex justify-end"><Button onclick={() => (issuedOpen = false)}>{t('ic.secretDone')}</Button></div>
	{/if}
</Dialog>
