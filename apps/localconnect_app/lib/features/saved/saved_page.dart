import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../auth/session.dart';
import '../discovery/presentation/business_card.dart';

final favouritesProvider = FutureProvider.autoDispose<List<Business>>((ref) {
  ref.watch(userIdProvider);
  return ref.watch(apiClientProvider).many('/favourites', Business.fromJson);
});

class SavedPage extends ConsumerWidget {
  const SavedPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'Saved businesses',
      children: [
        AsyncView(
          value: ref.watch(favouritesProvider),
          onRetry: () => ref.invalidate(favouritesProvider),
          data: (items) => items.isEmpty
              ? EmptyState(
                  icon: Icons.favorite_border,
                  title: 'Nothing saved yet',
                  message: 'Tap Save on a business to keep it here.',
                  action: FilledButton(onPressed: () => context.go('/'), child: const Text('Find businesses')),
                )
              : Column(children: [for (final b in items) BusinessCard(b)]),
        ),
      ],
    );
  }
}
