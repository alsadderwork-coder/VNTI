<script lang="ts">
	import { BadgeCheck } from '@lucide/svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { statusVariant } from '#lib/index.js';
	import { page } from '$app/state';
	import DateRange from '#lib/DateRange.svelte';
	import Pager from '#lib/Pager.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { AuthorisationView } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const day = (value: string | null | undefined) => fmt.date(value);
	// The change being made, shown in a dialog; revocation only asks, a second supervisor approves.
	let change = $state<{ id: string; number: string; to: string } | null>(null);
	let decide = $state<{ id: string; number: string; what: 'approve' | 'cancel'; own: boolean } | null>(null);
	const verb = (to: string) => (to === 'Active' ? t('auth.reinstate') : to === 'Suspended' ? t('auth.suspend') : t('auth.requestRevoke'));
	const action = (to: string) => (to === 'Active' ? 'reinstate' : to === 'Suspended' ? 'suspend' : 'revoke');
	const options = (a: AuthorisationView) =>
		a.status === 'Revoked' || a.status === 'Expired'
			? []
			: (a.status === 'Suspended' ? ['Active', 'Suspended', 'Revoked'] : ['Suspended', 'Revoked']).filter((to) => to !== 'Revoked' || !a.pendingRevocation);
	const reasonsFor = (to: string) => data.reasons.filter((r) => r.actions.includes(action(to) as never));
	const reasonLabel = (code: string | null | undefined) => (code ? (pick(data.reasons.find((r) => r.code === code)?.label, page.data.locale) ?? code) : '');
	// The last day of a suspension is after today, in the country's own days.
	const tomorrow = $derived.by(() => {
		const d = new Date(`${data.range.today}T00:00:00Z`);
		d.setUTCDate(d.getUTCDate() + 1);
		return d.toISOString().slice(0, 10);
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.authorisations')} subtitle={t('auth.description')} icon={BadgeCheck} />
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<FilterCard submitLabel={t('ui.search')} resetLabel={t('ui.reset')} resetHref="/authorisations">
		<DateRange range={data.range} />
		<Label>{t('apps.status')}<Select name="status" value={data.filters.status}>
			<option value="">{t('apps.all')}</option>
			{#each data.statuses as s (s)}<option value={s}>{status(s)}</option>{/each}
		</Select></Label>
		<Label>{t('auth.search.number')}<Input name="number" value={data.filters.number} maxlength={40} autocomplete="off" /></Label>
		<Label>{t('apps.search.passport')}<Input name="passport" value={data.filters.passport} maxlength={30} autocomplete="off" /></Label>
		<Label>{t('apps.search.name')}<Input name="name" value={data.filters.name} maxlength={120} autocomplete="off" /><span class="text-xs font-normal text-muted-foreground">{t('apps.search.nameHint')}</span></Label>
		<label class="flex items-center gap-2 self-end pb-2 text-sm"><input type="checkbox" name="pending" value="true" checked={data.filters.pending} class="size-4 accent-primary" />{t('auth.pendingOnly')}</label>
	</FilterCard>

	{#if data.authorisations.length === 0}
		<EmptyState title={t('auth.none')} icon={BadgeCheck} />
	{:else}
		<Table columns={[t('apps.number'), t('trips.traveller'), t('apps.search.passport'), t('auth.validUntil'), t('apps.status'), { label: t('ui.actions'), actions: true }]}>
			{#each data.authorisations as a (a.id)}
				<tr>
					<td><span class="font-mono">{a.authorisationNumber}</span><div><a class="font-mono text-xs text-primary hover:underline" href={`/applications/${a.applicationId}`}>{a.applicationNumber}</a></div></td>
					<td><bdi>{a.travellerName ?? '-'}</bdi></td>
					<td class="font-mono" dir="ltr">{a.passportNumber ?? '-'}</td>
					<td>{day(a.validUntil)}</td>
					<td>
						<Badge variant={(a.status === 'Suspended' ? 'warning' : statusVariant(a.status)) as never}>{status(a.status)}</Badge>
						{#if a.statusReasonCode && a.status !== 'Active'}<div class="mt-1 text-xs text-muted-foreground" title={a.statusNote ?? undefined}>{reasonLabel(a.statusReasonCode)}</div>{/if}
						{#if a.status === 'Suspended' && a.suspendedUntil}<div class="text-xs text-muted-foreground">{t('auth.until', { date: day(new Date(Date.parse(a.suspendedUntil) - 1).toISOString()) })}</div>{/if}
						{#if a.pendingRevocation}
							<div class="mt-1 rounded-md border border-destructive/40 bg-destructive/5 p-2 text-xs">
								<div class="font-medium text-destructive">{t('auth.pendingRevocation')}</div>
								<div>{t('auth.requestedBy', { name: a.pendingRevocation.requestedBy.name, date: when(a.pendingRevocation.requestedAt) })}</div>
								<div>{reasonLabel(a.pendingRevocation.reasonCode)}{a.pendingRevocation.note ? ` · ${a.pendingRevocation.note}` : ''}</div>
							</div>
						{/if}
					</td>
					<td class="actions">
						<div class="flex flex-wrap gap-2">
							{#each options(a) as to (to)}<Button size="sm" variant="outline" onclick={() => (change = { id: a.id, number: a.authorisationNumber, to })}>{to === 'Suspended' && a.status === 'Suspended' ? t('auth.changeSuspension') : verb(to)}</Button>{/each}
							{#if a.pendingRevocation}
								{@const own = a.pendingRevocation.requestedBy.id === data.me}
								{#if !own}<Button size="sm" variant="destructive" onclick={() => (decide = { id: a.id, number: a.authorisationNumber, what: 'approve', own })}>{t('auth.approveRevoke')}</Button>{/if}
								<Button size="sm" variant="outline" onclick={() => (decide = { id: a.id, number: a.authorisationNumber, what: 'cancel', own })}>{own ? t('auth.withdrawRevoke') : t('auth.declineRevoke')}</Button>
							{/if}
						</div>
					</td>
				</tr>
			{/each}
		</Table>
	{/if}
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>

<FormDialog
	bind:open={() => change !== null, (v) => !v && (change = null)}
	title={change ? `${verb(change.to)} ${change.number}` : ''}
	action="?/status"
	hidden={{ id: change?.id, number: change?.number, status: change?.to }}
	submitLabel={change ? verb(change.to) : ''}
	cancelLabel={t('ui.cancel')}
	variant={change?.to === 'Active' ? 'default' : 'destructive'}>
	{#if change}
		{#if change.to === 'Revoked'}<p class="text-sm text-muted-foreground">{t('auth.revokeHelp')}</p>{/if}
		<Label>{t('auth.reason')} <span class="text-destructive">*</span><Select name="reasonCode" required>
			<option value="">{t('auth.chooseReason')}</option>
			{#each reasonsFor(change.to) as r (r.code)}<option value={r.code}>{pick(r.label, page.data.locale)}</option>{/each}
		</Select></Label>
		<Label>{t('auth.note')}<Textarea name="note" rows={3} maxlength={1000} /><span class="text-xs font-normal text-muted-foreground">{t('auth.noteHint')}</span></Label>
		{#if change.to === 'Suspended'}
			<Label>{t('auth.suspendedUntil')}<DatePicker name="suspendedUntil" min={tomorrow} locale={page.data.locale} /><span class="text-xs font-normal text-muted-foreground">{t('auth.suspendedUntilHint')}</span></Label>
		{/if}
	{/if}
</FormDialog>

<FormDialog
	bind:open={() => decide !== null, (v) => !v && (decide = null)}
	title={decide ? `${decide.what === 'approve' ? t('auth.approveRevoke') : decide.own ? t('auth.withdrawRevoke') : t('auth.declineRevoke')} ${decide.number}` : ''}
	action={decide?.what === 'approve' ? '?/approve' : '?/cancel'}
	hidden={{ id: decide?.id, number: decide?.number }}
	submitLabel={decide?.what === 'approve' ? t('auth.approveRevoke') : t('auth.confirm')}
	cancelLabel={t('ui.cancel')}
	variant={decide?.what === 'approve' ? 'destructive' : 'default'}>
	{#if decide?.what === 'approve'}<p class="text-sm text-muted-foreground">{t('auth.approveHelp')}</p>{:else}<Label>{t('auth.note')}<Textarea name="note" rows={2} maxlength={1000} /></Label>{/if}
</FormDialog>
