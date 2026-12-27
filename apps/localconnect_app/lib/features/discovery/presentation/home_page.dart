import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/models.dart';
import '../../../core/network/api_providers.dart';
import '../../../core/widgets/common.dart';
import '../../auth/session.dart';
import 'business_card.dart';

typedef Search = ({String q, String location, int? categoryId, int page});

const _noSearch = (q: '', location: '', categoryId: null, page: 1);

final searchProvider = FutureProvider.autoDispose.family<Paged<Business>, Search>((ref, search) {
  return ref.watch(apiClientProvider).one(
    '/businesses',
    (j) => Paged.fromJson(j, Business.fromJson),
    query: {
      if (search.q.isNotEmpty) 'q': search.q,
      if (search.location.isNotEmpty) 'location': search.location,
      'categoryId': ?search.categoryId,
      'page': search.page,
    },
  );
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

  @override
  void dispose() {
    _query.dispose();
    _location.dispose();
    super.dispose();
  }

  void _apply({int? categoryId, int page = 1}) {
    setState(() => _search = (q: _query.text.trim(), location: _location.text.trim(), categoryId: categoryId, page: page));
  }

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    final categories = ref.watch(categoriesProvider);
    final results = ref.watch(searchProvider(_search));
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
              FilledButton.icon(
                onPressed: () => _apply(categoryId: _search.categoryId),
                icon: const Icon(Icons.search, size: 18),
                label: const Text('Search'),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        categories.maybeWhen(
          data: (items) => Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final c in items)
                FilterChip(
                  label: Text(c.name),
                  selected: _search.categoryId == c.id,
                  onSelected: (on) => _apply(categoryId: on ? c.id : null),
                ),
            ],
          ),
          orElse: () => const SizedBox.shrink(),
        ),
        const SizedBox(height: 20),
        Text('Verified businesses', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
        const SizedBox(height: 8),
        AsyncView(
          value: results,
          onRetry: () {
            ref.invalidate(categoriesProvider);
            ref.invalidate(searchProvider(_search));
          },
          data: (page) {
            if (page.items.isEmpty) {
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
                          _apply();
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
                if (page.page > 1 || page.hasMore)
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      TextButton(
                        onPressed: page.page > 1 ? () => _apply(categoryId: _search.categoryId, page: page.page - 1) : null,
                        child: const Text('Previous'),
                      ),
                      Text('Page ${page.page}'),
                      TextButton(
                        onPressed: page.hasMore ? () => _apply(categoryId: _search.categoryId, page: page.page + 1) : null,
                        child: const Text('Next'),
                      ),
                    ],
                  ),
              ],
            );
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
