<!--
	ADR-094: what this person may do with an approval that was given: suspend, reinstate, revoke, or answer a request that
	waits for a supervisor. The buttons follow the approval's status and Country settings, which the service worked out.
-->
<script lang="ts">
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import { pick } from '@vnti/ui/content-languages';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { ApprovalActions, AuthorisationStatusReason } from '#lib/types.js';

	let {
		approval,
		may,
		reasons
	}: {
		approval: { id: string; number: string; status: string; suspendedUntil?: string | null; reasonCode?: string | null };
		may: ApprovalActions | null | undefined;
		reasons: AuthorisationStatusReason[];
	} = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	let change = $state<ApprovalActions['actions'][number] | null>(null);
	let answer = $state<'approve' | 'decline' | 'withdraw' | null>(null);
	const name = (action: string) => t(action === 'suspend' && approval.status === 'Suspended' ? 'auth.changeSuspension' : (`auth.${action}` as never));
	const reasonLabel = (code: string | null | undefined) => (code ? pick(reasons.find((r) => r.code === code)?.label, page.data.locale) || code : '');
	// The last day of a suspension is after today.
	const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);
	const pending = $derived(may?.pending);
</script>

{#if approval.status === 'Suspended' || approval.status === 'Revoked'}
	<p class="text-xs text-muted-foreground">{[reasonLabel(approval.reasonCode), approval.status === 'Suspended' && approval.suspendedUntil ? t('auth.until', { date: f.date(new Date(Date.parse(approval.suspendedUntil) - 1).toISOString()) }) : ''].filter(Boolean).join('. ')}</p>
{/if}
{#if pending}
	<div class="grid gap-2 rounded-lg border border-warning/40 bg-warning-subtle p-3 text-sm">
		<div class="flex flex-wrap items-center gap-2"><Badge variant="warning">{t('status.AwaitingSupervisor')}</Badge><strong>{t(`auth.${pending.action}`)}</strong></div>
		<p>{t('auth.requestedBy', { name: pending.requestedBy.name, date: f.dateTime(pending.requestedAt) })}</p>
		<p class="text-muted-foreground">{[reasonLabel(pending.reasonCode), pending.note].filter(Boolean).join('. ')}</p>
		<p class="text-xs text-muted-foreground">{t('approval.waitingHelp')}</p>
		<div class="flex flex-wrap gap-2">
			{#if may?.canApprove}<Button size="sm" onclick={() => (answer = 'approve')}>{t('approval.approve')}</Button>{/if}
			{#if may?.canDecline}<Button size="sm" variant="outline" onclick={() => (answer = 'decline')}>{t('approval.decline')}</Button>{/if}
			{#if may?.canWithdraw}<Button size="sm" variant="outline" onclick={() => (answer = 'withdraw')}>{t('auth.withdrawRevoke')}</Button>{/if}
		</div>
	</div>
{/if}
{#if may?.actions.length}
	<div class="grid gap-1.5">
		<div class="flex flex-wrap gap-2">
			{#each may.actions as a (a.action)}<Button size="sm" variant="outline" onclick={() => (change = a)}>{name(a.action)}</Button>{/each}
		</div>
		<p class="text-xs text-muted-foreground">{t('approval.everyTrip')}</p>
	</div>
{/if}

<FormDialog
	bind:open={() => change !== null, (v) => !v && (change = null)}
	title={change ? `${name(change.action)}: ${approval.number}` : ''}
	action="?/approvalStatus"
	hidden={{ id: approval.id, number: approval.number, action: change?.action }}
	submitLabel={change ? (change.rule === 'at-once' ? name(change.action) : t('approval.ask')) : ''}
	cancelLabel={t('ui.cancel')}
	variant={change?.action === 'reinstate' ? 'default' : 'destructive'}>
	{#if change}
		<p class="text-sm">{t(change.action === 'reinstate' ? 'approval.reinstateHelp' : change.action === 'revoke' ? 'approval.revokeHelp' : 'approval.everyTrip')}</p>
		<p class="text-sm text-muted-foreground">{t(change.rule === 'at-once' ? 'approval.told' : 'approval.needsSupervisor')}</p>
		<Label>{t('auth.reason')}<Select name="reasonCode" required>
			<option value="">{t('auth.chooseReason')}</option>
			{#each reasons.filter((r) => r.actions.includes(change!.action)) as r (r.code)}<option value={r.code}>{pick(r.label, page.data.locale)}</option>{/each}
		</Select></Label>
		<Label>{t('auth.note')}<Textarea name="note" rows={3} maxlength={1000} /><span class="text-xs font-normal text-muted-foreground">{t('auth.noteHint')}</span></Label>
		{#if change.action === 'suspend'}
			<Label>{t('auth.suspendedUntil')}<DatePicker name="suspendedUntil" min={tomorrow} locale={page.data.locale} /><span class="text-xs font-normal text-muted-foreground">{t('auth.suspendedUntilHint')}</span></Label>
		{/if}
	{/if}
</FormDialog>

<FormDialog
	bind:open={() => answer !== null, (v) => !v && (answer = null)}
	title={answer && pending ? `${t(answer === 'approve' ? 'approval.approve' : answer === 'decline' ? 'approval.decline' : 'auth.withdrawRevoke')}: ${t(`auth.${pending.action}`)}` : ''}
	description={approval.number}
	action="?/approvalAnswer"
	hidden={{ id: approval.id, answer }}
	submitLabel={t('auth.confirm')}
	cancelLabel={t('ui.cancel')}>
	{#if answer === 'approve'}<p class="text-sm">{t(pending?.action === 'revoke' ? 'approval.revokeHelp' : 'approval.told')}</p>{:else}<Label>{t('auth.note')}<Textarea name="note" rows={2} maxlength={1000} /></Label>{/if}
</FormDialog>
