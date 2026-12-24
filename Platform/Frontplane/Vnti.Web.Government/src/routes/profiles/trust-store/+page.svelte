<script lang="ts">
	import { KeyRound, Plus } from '@lucide/svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f } = $derived(i18n(page.data.locale));
	type Anchor = (typeof data.anchors)[number];
	let importing = $state(false);
	let crlFor = $state<Anchor | null>(null);
	let withdrawing = $state<Anchor | null>(null);
	// The home service records who imported as a display string; compare with this account's identifiers.
	const mine = (a: Anchor) => [data.self, data.selfName, data.selfEmail].includes(a.importedBy);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.profiles.trustStore')} subtitle={t('trust.description')} icon={KeyRound}>
		{#snippet actions()}<Button onclick={() => (importing = true)}><Plus />{t('trust.import')}</Button>{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	{#if data.anchors.length === 0}<EmptyState title={t('trust.none')} icon={KeyRound} />{/if}
	{#each data.anchors as a (a.id)}
		<Card>
			<CardHeader icon={KeyRound}>
				<CardTitle><span dir="ltr">{a.issuingCountry}: {a.subject}</span></CardTitle>
				{#snippet actions()}<Badge variant={a.status === 'PendingApproval' ? 'warning' : a.status === 'Withdrawn' ? 'outline' : 'success'}>{a.status}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-2 text-sm">
				<p class="font-mono text-xs break-all text-muted-foreground" dir="ltr">SHA-256 {a.thumbprint}</p>
				<p class="text-muted-foreground">{t('trust.validity', { from: a.notBefore.slice(0, 10), to: a.notAfter.slice(0, 10), source: a.source })}</p>
				<p class="text-muted-foreground">
					{t('trust.imported', { who: a.importedBy, when: f.dateTime(a.importedAt) })}{#if a.approvedBy}{' '}{t('trust.approvedBy', { who: a.approvedBy, when: f.dateTime(a.approvedAt) })}{/if}
				</p>
				<p class="text-muted-foreground">
					{#if a.crlThisUpdate}{t('trust.crl', { issued: f.dateTime(a.crlThisUpdate), next: f.dateTime(a.crlNextUpdate), revoked: a.revokedCount })}{:else}{t('trust.noCrl')}{/if}
				</p>
				{#if a.status === 'PendingApproval' && mine(a)}<p class="text-muted-foreground">{t('trust.secondAdmin')}</p>{/if}
				{#if a.status !== 'Withdrawn'}
					<div class="flex flex-wrap gap-2 pt-1">
						{#if a.status === 'PendingApproval' && !mine(a)}
							<form method="POST" action="?/approve"><input type="hidden" name="id" value={a.id} /><Button type="submit" size="sm">{t('trust.approve')}</Button></form>
						{/if}
						<Button size="sm" variant="outline" onclick={() => (crlFor = a)}>{t('trust.importCrl')}</Button>
						<Button size="sm" variant="outline" class="border-destructive/40 text-destructive hover:border-destructive hover:bg-destructive/5" onclick={() => (withdrawing = a)}>{t('trust.withdraw')}</Button>
					</div>
				{/if}
			</CardContent>
		</Card>
	{/each}
</div>

<FormDialog bind:open={importing} title={t('trust.import')} description={t('trust.import.description')} action="?/import" submitLabel={t('trust.importSubmit')} cancelLabel={t('ui.cancel')}>
	<Label>{t('trust.issuing')}<Input name="issuingCountry" required maxlength={3} pattern="[A-Za-z]{3}" class="uppercase" autocomplete="off" /></Label>
	<Label>{t('trust.source')}<Input name="source" required maxlength={300} /></Label>
	<Label>{t('trust.certificate')}<Textarea name="certificate" required rows={6} class="font-mono text-xs" dir="ltr" /></Label>
</FormDialog>

<FormDialog bind:open={() => crlFor !== null, (v) => !v && (crlFor = null)} title={t('trust.importCrl')} description={t('trust.crl.description')} action="?/crl" hidden={{ id: crlFor?.id }} submitLabel={t('trust.importCrl')} cancelLabel={t('ui.cancel')}>
	<Label>{t('trust.crlText')}<Textarea name="crl" required rows={6} class="font-mono text-xs" dir="ltr" /></Label>
</FormDialog>

<FormDialog bind:open={() => withdrawing !== null, (v) => !v && (withdrawing = null)} title={t('trust.withdraw')} description={withdrawing?.subject} action="?/withdraw" hidden={{ id: withdrawing?.id }} submitLabel={t('trust.withdraw')} cancelLabel={t('ui.cancel')} variant="destructive">
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
