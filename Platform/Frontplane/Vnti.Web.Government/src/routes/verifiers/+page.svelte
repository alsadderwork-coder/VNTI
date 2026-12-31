<script lang="ts">
	import { KeyRound, ScanLine } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.verifiers')} subtitle={t('ver.description')} icon={ScanLine} />
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Table columns={[t('ver.clientId'), t('case.name'), t('ver.claimSet'), t('staff.active'), t('ver.registered')]}>
					{#each data.verifiers as v (v.id)}
						<tr>
							<td class="font-mono">{v.clientId}</td>
							<td>{v.name}</td>
							<td><Badge variant="outline">{v.claimSet}</Badge></td>
							<td>{v.active ? t('common.yes') : t('common.no')}</td>
							<td>{when(v.createdAt)}</td>
						</tr>
					{/each}
	</Table>
	<Card>
		<CardHeader icon={KeyRound}><CardTitle>{t('ver.register')}</CardTitle><CardDescription>{t('ver.register.description')}</CardDescription></CardHeader>
		<CardContent>
			<form method="POST" action="?/register" class="grid gap-4">
				<div class="grid gap-4 sm:grid-cols-3">
					<Label>{t('ver.clientId')}<Input name="clientId" required /></Label>
					<Label>{t('case.name')}<Input name="name" required /></Label>
					<Label>{t('ver.claimSet')}<Select name="claimSet"><option value="carrier">{t('ver.carrier')}</option><option value="border">{t('ver.border')}</option></Select></Label>
				</div>
				<Label>{t('ver.jwk')}<Textarea name="publicJwk" required class="font-mono text-xs" /></Label>
				<div><Button type="submit">{t('ver.submit')}</Button></div>
			</form>
		</CardContent>
	</Card>
</div>
