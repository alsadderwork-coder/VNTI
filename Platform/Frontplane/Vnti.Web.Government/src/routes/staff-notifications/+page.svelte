<script lang="ts">
	import { Bell, CheckCheck } from '@lucide/svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	/** ADR-097: about the CSCA trust store, not a case; the message holds who, how many and which countries. */
	const known = (n: { code?: string | null; message: string }) => {
		const text = n.code ? t(`sn.code.${n.code}` as never) : '';
		return text && text !== `sn.code.${n.code}` ? text : n.message;
	};
	const trust = (n: { code?: string | null }) => !!n.code?.startsWith('trust-store-');
</script>

<div class="space-y-4">
	<PageHeader title={t('sn.title')} subtitle={t('sn.subtitle')} icon={Bell}>
		{#snippet actions()}
			{#if data.notifications.unread > 0}
				<form method="POST" action="?/readAll"><Button type="submit" size="sm" variant="outline"><CheckCheck class="size-4" />{t('sn.readAll')}</Button></form>
			{/if}
		{/snippet}
	</PageHeader>

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	{#if data.notifications.items.length === 0}
		<EmptyState title={t('sn.empty')} description={t('sn.emptyHelp')} />
	{:else}
		<Card>
			<CardContent class="divide-y p-0">
				{#each data.notifications.items as n (n.id)}
					<form method="POST" action="?/open" class="flex items-start gap-3 p-4">
						<input type="hidden" name="id" value={n.id} />
						{#if trust(n)}<input type="hidden" name="to" value="trust-store" />{/if}
						<input type="hidden" name="applicationId" value={n.applicationId ?? ''} />
						<span class={['mt-1.5 size-2 shrink-0 rounded-full', n.readAt ? 'bg-transparent' : 'bg-primary']} aria-hidden="true"></span>
						<div class="min-w-0 flex-1 space-y-1">
							<p class={n.readAt ? 'text-muted-foreground' : 'font-medium'}>{known(n)}</p>
							{#if trust(n)}<p class="text-sm"><bdi>{n.message}</bdi></p>{/if}
							<p class="text-xs text-muted-foreground">
								{#if n.applicationNumber}<span class="font-mono" dir="ltr">{n.applicationNumber}</span> · {/if}{fmt.dateTime(n.createdAt)}
								{#if !n.readAt}<Badge variant="secondary" class="ms-2">{t('sn.new')}</Badge>{/if}
							</p>
						</div>
						<Button type="submit" size="sm" variant="ghost">{trust(n) ? t('sn.openTrust') : n.applicationId ? t('sn.openCase') : t('sn.markRead')}</Button>
					</form>
				{/each}
			</CardContent>
		</Card>
	{/if}
</div>
