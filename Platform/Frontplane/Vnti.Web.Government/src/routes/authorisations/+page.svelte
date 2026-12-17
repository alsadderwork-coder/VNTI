<script lang="ts">
	import { BadgeCheck } from '@lucide/svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import Label from '@vnti/ui/label.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { statusVariant } from '#lib/index.js';
	import { page } from '$app/state';
	import Pager from '#lib/Pager.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	// The change being made, shown in a dialog.
	let change = $state<{ id: string; number: string; to: string } | null>(null);
	const verb = (to: string) => (to === 'Active' ? t('auth.reinstate') : to === 'Suspended' ? t('auth.suspend') : t('auth.revoke'));
	const options = (status: string) =>
		status === 'Suspended' ? ['Active', 'Revoked'] : status === 'Revoked' || status === 'Expired' ? [] : ['Suspended', 'Revoked'];
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.authorisations')} subtitle={t('auth.description')} icon={BadgeCheck} />
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Table columns={[t('apps.number'), t('auth.application'), t('apps.product'), t('auth.validUntil'), t('apps.status'), { label: t('ui.actions'), actions: true }]}>
		{#each data.authorisations as a (a.id)}
			<tr>
				<td class="font-mono">{a.authorisationNumber}</td>
				<td><a class="font-mono text-primary hover:underline" href={`/applications/${a.applicationId}`}>{a.applicationNumber}</a></td>
				<td>{a.productCode}</td>
				<td>{when(a.validUntil)}</td>
				<td><Badge variant={statusVariant(a.status) as never}>{status(a.status)}</Badge></td>
				<td class="actions">{#if options(a.status).length}<div class="flex flex-wrap gap-2">{#each options(a.status) as to (to)}<Button size="sm" variant="outline" onclick={() => (change = { id: a.id, number: a.authorisationNumber, to })}>{verb(to)}</Button>{/each}</div>{/if}</td>
			</tr>
		{:else}
			<tr><td colspan="6" class="py-10 text-center text-muted-foreground">{t('auth.none')}</td></tr>
		{/each}
	</Table>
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
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
