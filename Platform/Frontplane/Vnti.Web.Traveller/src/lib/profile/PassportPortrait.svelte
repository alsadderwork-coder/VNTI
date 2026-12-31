<!--
	ADR-083 (Ahmad 29 December 2026): the photo found on the picture of the passport page, which the selfie is compared
	with. Nothing is shown where the country has no face service to cut it out.
-->
<script lang="ts">
	let { src, t }: { src: string; t: (key: string) => string } = $props();
	let shown = $state(false);
	let photo = $state<HTMLImageElement>();
	// The browser may have loaded it before this page's script ran, and then says nothing more. Listeners, because the
	// page's security policy blocks handlers written into the element.
	$effect(() => {
		const image = photo;
		if (!image) return;
		const look = () => (shown = image.complete && image.naturalWidth > 0);
		look();
		image.addEventListener('load', look);
		image.addEventListener('error', look);
		return () => {
			image.removeEventListener('load', look);
			image.removeEventListener('error', look);
		};
	});
</script>

<div class={shown ? 'flex flex-wrap items-center gap-4 rounded-lg border p-3 text-sm' : 'sr-only'} aria-hidden={!shown}>
	<img bind:this={photo} {src} alt={t('profile.passport.portrait')} class="aspect-[3/4] w-28 rounded-lg border bg-muted object-cover" />
	<div class="grid max-w-md gap-1">
		<span class="font-medium">{t('profile.passport.portrait')}</span>
		<span class="text-xs text-muted-foreground">{t('profile.passport.portraitHelp')}</span>
	</div>
</div>
