import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/location.dart';
import '../../../core/models.dart';
import '../../../core/network/api_providers.dart';
import '../../../core/widgets/common.dart';
import '../../auth/session.dart';
import 'business_card.dart';

/// [near] is set only after the user taps "Near me".
typedef Search = ({String q, String location, int? categoryId, int page, Position2D? near, int radiusKm});

const Search _noSearch = (q: '', location: '', categoryId: null, page: 1, near: null, radiusKm: 25);

final externalPlacesProvider = FutureProvider.autoDispose.family<Map<String, dynamic>, Search>((ref, search) async {
  final query = [search.q, search.location].where((v) => v.trim().isNotEmpty).join(' ').trim();
  if (query.length < 2 && search.near == null) {
    return {'configured': false, 'places': <dynamic>[], 'message': 'Search for a business or enter an area to discover nearby places.'};
  }
  final api = ref.watch(apiClientProvider);
  final position = search.near;
  final result = await api.post('/businesses/external-search', {
    'query': query.isEmpty ? 'businesses near me' : query,
    if (position != null) 'latitude': position.latitude,
    if (position != null) 'longitude': position.longitude,
    'radiusMeters': search.radiusKm * 1000,
    'limit': 10,
    'languageCode': 'en',
  });
  return Map<String, dynamic>.from(result as Map);
});

final searchProvider = FutureProvider.autoDispose.family<Paged<Business>, Search>((ref, search) async {
  refreshWhileVisible(ref, interval: const Duration(seconds: 30));
  final api = ref.watch(apiClientProvider);
  final filters = {
    if (search.q.isNotEmpty) 'q': search.q,
    if (search.location.isNotEmpty) 'location': search.location,
    'categoryId': ?search.categoryId,
    'page': search.page,
  };
  final near = search.near;
  if (near == null) {
    return api.one('/businesses', (j) => Paged.fromJson(j, Business.fromJson), query: filters);
  }
  // POSTed so the position never appears in a URL or a server's access log.
  final data = await api.post('/businesses/nearby', {
    ...filters,
    'latitude': near.latitude,
    'longitude': near.longitude,
    'radiusKm': search.radiusKm,
  });
  return Paged.fromJson(data as Json, Business.fromJson);
});

class HomePage extends ConsumerStatefulWidget {
  const HomePage({super.key});

  @override
  ConsumerState<HomePage> createState() => _HomePageState();
}

class _HomePageState extends ConsumerState<HomePage> {
  final _query = TextEditingController();
  final _location = TextEditingController();
  Search _search = _noSearch;
  bool _locating = false;
  String? _locationError;

  @override
  void dispose() {
    _query.dispose();
    _location.dispose();
    super.dispose();
  }

  void _apply({int? categoryId, int page = 1, Position2D? near, int? radiusKm, bool stopNearby = false}) {
    setState(
      () => _search = (
        q: _query.text.trim(),
        location: _location.text.trim(),
        categoryId: categoryId,
        page: page,
        near: stopNearby ? null : near ?? _search.near,
        radiusKm: radiusKm ?? _search.radiusKm,
      ),
    );
  }

  Future<void> _nearMe() async {
    setState(() {
      _locating = true;
      _locationError = null;
    });
    try {
      final position = await ref.read(locationServiceProvider).current();
      if (mounted) _apply(categoryId: _search.categoryId, near: position);
    } catch (error) {
      if (mounted) setState(() => _locationError = errorText(error));
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final categories = ref.watch(categoriesProvider);
    final results = ref.watch(searchProvider(_search));
    final externalPlaces = ref.watch(externalPlacesProvider(_search));
    final wide = MediaQuery.sizeOf(context).width >= 700;
    final signedOut = ref.watch(sessionProvider).user == null;

    final queryField = TextField(
      controller: _query,
      textInputAction: TextInputAction.search,
      decoration: InputDecoration(labelText: 'Business or service', prefixIcon: const Icon(Icons.search), filled: true, fillColor: scheme.surface),
      onSubmitted: (_) => _apply(categoryId: _search.categoryId),
    );
    final locationField = TextField(
      controller: _location,
      textInputAction: TextInputAction.search,
      decoration: InputDecoration(labelText: 'Town or area', prefixIcon: const Icon(Icons.place_outlined), filled: true, fillColor: scheme.surface),
      onSubmitted: (_) => _apply(categoryId: _search.categoryId),
    );

    return PageBody(
      maxWidth: 1100,
      children: [
        Container(
          padding: EdgeInsets.all(wide ? 32 : 20),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(24),
            gradient: LinearGradient(colors: [scheme.primaryContainer, scheme.surfaceContainerHighest]),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('Discover what’s local.', style: Theme.of(context).textTheme.headlineMedium?.copyWith(fontWeight: FontWeight.w800)),
              const SizedBox(height: 6),
              const Text('Find trusted businesses, services and people in your community.'),
              const SizedBox(height: 20),
              if (wide)
                Row(children: [Expanded(flex: 3, child: queryField), const SizedBox(width: 12), Expanded(flex: 2, child: locationField)])
              else ...[queryField, const SizedBox(height: 10), locationField],
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  FilledButton.icon(
                    onPressed: () => _apply(categoryId: _search.categoryId),
                    icon: const Icon(Icons.search, size: 18),
                    label: const Text('Search'),
                  ),
                  FilledButton.tonalIcon(
                    onPressed: _locating ? null : _nearMe,
                    icon: const Icon(Icons.my_location, size: 18),
                    label: Text(_locating ? 'Finding you' : 'Near me'),
                  ),
                  OutlinedButton.icon(
                      onPressed: () => context.go('/assistant'),
                      icon: const Icon(Icons.assistant_outlined, size: 18),
                      label: const Text('Help me choose'),
                    ),
                ],
              ),
              if (_locationError != null) ...[
                const SizedBox(height: 8),
                Semantics(liveRegion: true, child: Text(_locationError!, style: TextStyle(color: scheme.error))),
              ],
              if (_search.near != null) ...[
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    for (final km in const [5, 10, 25, 50, 100])
                      ChoiceChip(
                        label: Text('$km km'),
                        selected: _search.radiusKm == km,
                        onSelected: (_) => _apply(categoryId: _search.categoryId, radiusKm: km),
                      ),
                    TextButton(
                      onPressed: () => _apply(categoryId: _search.categoryId, stopNearby: true),
                      child: const Text('Stop using my location'),
                    ),
                  ],
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 20),
        categories.when(
          data: (items) => Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final category in items)
                FilterChip(
                  label: Text(category.name),
                  selected: _search.categoryId == category.id,
                  onSelected: (on) => _apply(categoryId: on ? category.id : null),
                ),
            ],
          ),
          loading: () => const LinearProgressIndicator(),
          error: (error, _) => Row(
            children: [
              const Expanded(child: Text('Categories could not load.')),
              TextButton(
                onPressed: () => ref.invalidate(categoriesProvider),
                child: const Text('Retry'),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        Text(_search.near == null ? 'Verified businesses' : 'Nearest verified businesses', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
        const SizedBox(height: 8),
        AsyncView(
          value: results,
          onRetry: () {
            ref.invalidate(categoriesProvider);
            ref.invalidate(searchProvider(_search));
          },
          data: (page) {
            if (page.items.isEmpty) {
              if (_search.near != null) {
                return EmptyState(
                  icon: Icons.location_off_outlined,
                  title: 'No businesses within ${_search.radiusKm} km',
                  message: 'Some businesses have not added map coordinates yet. Widen the search or use the town/area field to find listings without GPS locations.',
                  action: Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    alignment: WrapAlignment.center,
                    children: [
                      OutlinedButton(
                        onPressed: () => _apply(categoryId: _search.categoryId, radiusKm: 100),
                        child: const Text('Search within 100 km'),
                      ),
                      FilledButton(
                        onPressed: () => _apply(categoryId: _search.categoryId, stopNearby: true),
                        child: const Text('Use town or area instead'),
                      ),
                    ],
                  ),
                );
              }
              final filtered = _search != _noSearch;
              return EmptyState(
                icon: Icons.store_mall_directory_outlined,
                title: filtered ? 'No businesses match your search' : 'No verified businesses yet',
                message: filtered
                    ? 'Try a different word, area or category.'
                    : 'Business profiles appear here once owners join and are verified.',
                action: filtered
                    ? OutlinedButton(
                        onPressed: () {
                          _query.clear();
                          _location.clear();
                          _apply(stopNearby: true);
                        },
                        child: const Text('Clear search'),
                      )
                    : null,
              );
            }
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (final business in page.items) BusinessCard(business),
                Pager(page: page.page, hasMore: page.hasMore, onPage: (p) => _apply(categoryId: _search.categoryId, page: p)),
              ],
            );
          },
        ),
        const SizedBox(height: 24),
        Text('More businesses nearby', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
        const SizedBox(height: 6),
        const Text('External Google Maps discovery. These businesses are not yet claimed or verified on LocalConnect.'),
        const SizedBox(height: 8),
        externalPlaces.when(
          loading: () => const LinearProgressIndicator(),
          error: (error, _) => Row(children: [
            const Expanded(child: Text('External discovery is temporarily unavailable.')),
            TextButton(onPressed: () => ref.invalidate(externalPlacesProvider(_search)), child: const Text('Retry')),
          ]),
          data: (data) {
            final places = (data['places'] as List<dynamic>? ?? []);
            if (data['configured'] != true) {
              return Card(child: ListTile(
                leading: const Icon(Icons.public),
                title: const Text('Google Places is not configured yet'),
                subtitle: Text(data['message']?.toString() ?? 'Ask the administrator to configure external discovery.'),
              ));
            }
            if (places.isEmpty) {
              return Card(child: ListTile(
                leading: const Icon(Icons.search_off),
                title: const Text('No external matches found'),
                subtitle: Text(data['message']?.toString() ?? 'Try a wider search area.'),
              ));
            }
            return Column(children: [
              for (final item in places)
                Card(child: ListTile(
                  leading: const Icon(Icons.storefront_outlined),
                  title: Text(item['name']?.toString() ?? 'Business'),
                  subtitle: Text([
                    item['address']?.toString() ?? '',
                    if (item['rating'] != null) '★ ${item['rating']} (${item['userRatingCount'] ?? 0})',
                    'From Google Maps · Not yet claimed',
                  ].where((v) => v.isNotEmpty).join(' · ')),
                  isThreeLine: true,
                )),
            ]);
          },
        ),
        if (signedOut) ...[
          const SizedBox(height: 24),
          Card(
            child: ListTile(
              contentPadding: const EdgeInsets.all(18),
              leading: const Icon(Icons.storefront_outlined),
              title: const Text('Own a local business?', style: TextStyle(fontWeight: FontWeight.w700)),
              subtitle: const Text('Create your free listing and manage customer enquiries with BizAssist.'),
              trailing: const Icon(Icons.arrow_forward),
              onTap: () => context.go('/signin'),
            ),
          ),
        ],
      ],
    );
  }
}
