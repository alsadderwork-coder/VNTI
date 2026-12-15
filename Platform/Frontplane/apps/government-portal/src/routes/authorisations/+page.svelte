<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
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
	const options = (status: string) =>
		status === 'Suspended' ? ['Active', 'Revoked'] : status === 'Revoked' || status === 'Expired' ? [] : ['Suspended', 'Revoked'];
</script>

<div class="grid gap-4">
	<h1 class="text-2xl font-semibold">{t('nav.authorisations')}</h1>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('apps.number')}</th><th>{t('auth.application')}</th><th>{t('apps.product')}</th><th>{t('auth.validUntil')}</th><th>{t('apps.status')}</th><th>{t('common.change')}</th></tr>
				</thead>
				<tbody>
					{#each data.authorisations as a (a.id)}
						<tr class="border-t align-top">
							<td class="py-2 font-mono">{a.authorisationNumber}</td>
							<td><a class="font-mono underline" href={`/applications/${a.applicationId}`}>{a.applicationNumber}</a></td>
							<td>{a.productCode}</td>
							<td>{when(a.validUntil)}</td>
							<td><Badge variant={statusVariant(a.status) as never}>{status(a.status)}</Badge></td>
							<td>
								{#if options(a.status).length}
									<form method="POST" action="?/status" class="flex flex-wrap gap-2">
										<input type="hidden" name="id" value={a.id} />
										<input type="hidden" name="number" value={a.authorisationNumber} />
										<Select name="status" class="w-32">
											{#each options(a.status) as o (o)}<option value={o}>{o === 'Active' ? t('auth.reinstate') : o === 'Suspended' ? t('auth.suspend') : t('auth.revoke')}</option>{/each}
										</Select>
										<Input name="reason" required placeholder={t('common.reason')} class="w-48" />
										<Button type="submit" size="sm" variant="outline">{t('common.apply')}</Button>
									</form>
								{/if}
							</td>
						</tr>
					{:else}
						<tr><td colspan="6" class="py-6 text-center text-muted-foreground">{t('auth.none')}</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
	<Pager page={data.paging.page} size={data.paging.size} total={data.paging.total} />
</div>
