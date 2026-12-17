<script lang="ts" module>
	/** Capitals (latitude, longitude) of the countries the platform can be deployed for. Others are left out of the map. */
	const places: Record<string, [number, number]> = {
		BB: [13.1, -59.62],
		BS: [25.04, -77.35],
		GY: [6.8, -58.16],
		HT: [18.54, -72.34],
		JM: [17.97, -76.79],
		SR: [5.87, -55.17],
		TT: [10.65, -61.52]
	};
	/** Trinidad's name is written beside its point: below Barbados it would run into the route. */
	const beside = new Set(['TT']);

	const W = 620;
	const H = 400;
</script>

<script lang="ts">
	import { cn } from './utils.js';

	/**
	 * A chart of the destinations at their real positions (ADR-048). With `origin`, dashed routes lead from the
	 * traveller's one profile to each of them. Always drawn left to right: a map is not mirrored for Arabic.
	 * The route lines take the country's second brand colour, lightened to stand out on the panel.
	 */
	let {
		countries,
		origin,
		class: className
	}: { countries: { code: string; name: string }[]; origin?: { title: string; detail: string }; class?: string } = $props();

	const points = $derived(countries.filter((c) => places[c.code]).map((c) => ({ ...c, lat: places[c.code]![0], lon: places[c.code]![1] })));
	// The eastern Caribbean, widened when a destination lies outside it. One scale for both axes.
	// One country alone (an officer portal) stands in the middle instead.
	const view = $derived.by(() => {
		if (points.length === 1) return { scale: W / 24, west: points[0]!.lon - 12, north: points[0]!.lat + H / (W / 24) / 2 };
		const west = Math.min(-80, ...points.map((p) => p.lon - 3));
		const east = Math.max(-56, ...points.map((p) => p.lon + 3));
		const south = Math.min(8, ...points.map((p) => p.lat - 2.5));
		const north = Math.max(22, ...points.map((p) => p.lat + 4));
		const scale = Math.min(W / (east - west), H / (north - south));
		return { scale, west: (west + east) / 2 - W / scale / 2, north: (south + north) / 2 + H / scale / 2 };
	});
	const x = (lon: number) => (lon - view.west) * view.scale;
	const y = (lat: number) => (view.north - lat) * view.scale;
	const every = (from: number, to: number) => {
		const list: number[] = [];
		for (let v = Math.ceil(from / 4) * 4; v <= to; v += 4) list.push(v);
		return list;
	};
	const meridians = $derived(every(view.west, view.west + W / view.scale));
	const parallels = $derived(every(view.north - H / view.scale, view.north));
	const start = { x: 323, y: 62 };
	const route = (px: number, py: number) => `M${start.x} ${start.y + 26} Q${(start.x + px) / 2 + (px < start.x ? -30 : 40)} ${(start.y + py) / 2 - 30} ${px} ${py}`;
</script>

{#if points.length}
	<svg viewBox="0 0 {W} {H}" direction="ltr" role="img" aria-label={points.map((p) => p.name).join(', ')} class={cn('block w-full font-sans', className)}>
		<g stroke="#fff" stroke-opacity="0.1">
			{#each meridians as lon (lon)}<line x1={x(lon)} y1="0" x2={x(lon)} y2={H} />{/each}
			{#each parallels as lat (lat)}<line x1="0" y1={y(lat)} x2={W} y2={y(lat)} />{/each}
		</g>
		<g class="hidden sm:block" fill="#fff" fill-opacity="0.45" font-size="10.5" font-weight="500" aria-hidden="true">
			{#each meridians.filter((lon) => x(lon) > 50 && x(lon) < W - 40) as lon (lon)}<text x={x(lon) + 5} y={H - 7}>{Math.abs(lon)}°W</text>{/each}
			{#each parallels.filter((lat) => y(lat) > 100 && y(lat) < H - 24) as lat (lat)}<text x="5" y={y(lat) - 5}>{lat}°N</text>{/each}
		</g>
		{#each points as p (p.code)}
			{#if origin}<path d={route(x(p.lon), y(p.lat))} fill="none" class="stroke-[color-mix(in_oklab,var(--brand-accent)_45%,white)]" stroke-width="1.75" stroke-dasharray="5 5" />{/if}
		{/each}
		{#each points as p (p.code)}
			<circle cx={x(p.lon)} cy={y(p.lat)} r="11" fill="#fff" fill-opacity="0.18" />
			<circle cx={x(p.lon)} cy={y(p.lat)} r="5" fill="#fff" />
			<text x={x(p.lon) - (beside.has(p.code) ? 18 : 0)} y={y(p.lat) + (beside.has(p.code) ? 5 : 31)} text-anchor={beside.has(p.code) ? 'end' : 'middle'} fill="#fff" font-weight="600" class="text-[23px] sm:text-[15px]">{p.name}</text>
		{/each}
		{#if origin}
			<g transform="translate({start.x - 84} {start.y - 32})">
				<rect width="168" height="58" rx="10" fill="#fff" />
				<circle cx="29" cy="29" r="15" fill="#e6f0ff" />
				<path d="M22 29l5 5 9-10" fill="none" stroke="#2563eb" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" />
				<text x="54" y="26" fill="#030519" font-weight="650" class="text-[19px] max-sm:translate-y-2.5 sm:text-[14px]">{origin.title}</text>
				<text x="54" y="43" fill="#5f6871" font-weight="500" class="hidden text-[12px] sm:block">{origin.detail}</text>
			</g>
		{/if}
	</svg>
{/if}
