import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../core/models.dart';
import '../features/auth/session.dart';

typedef _Destination = ({String path, String label, IconData icon});

const _discover = (path: '/', label: 'Discover', icon: Icons.explore_outlined);
const _account = (path: '/account', label: 'Account', icon: Icons.person_outline);

List<_Destination> _destinations(Role? role) => switch (role) {
      null => const [_discover, (path: '/signin', label: 'Sign in', icon: Icons.login)],
      Role.customer => const [
          _discover,
          (path: '/saved', label: 'Saved', icon: Icons.favorite_border),
          (path: '/enquiries', label: 'Enquiries', icon: Icons.chat_bubble_outline),
          (path: '/quotes', label: 'Quotes', icon: Icons.request_quote_outlined),
          _account,
        ],
      Role.businessOwner => const [
          _discover,
          (path: '/biz', label: 'BizAssist', icon: Icons.storefront_outlined),
          (path: '/biz/enquiries', label: 'Inbox', icon: Icons.inbox_outlined),
          (path: '/biz/quotes', label: 'Quotes', icon: Icons.request_quote_outlined),
          _account,
        ],
      Role.admin => const [
          _discover,
          (path: '/admin', label: 'Admin', icon: Icons.admin_panel_settings_outlined),
          _account,
        ],
    };

class AppShell extends ConsumerWidget {
  const AppShell({super.key, required this.location, required this.child});

  final String location;
  final Widget child;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(sessionProvider);
    final items = _destinations(session.user?.role);
    final wide = MediaQuery.sizeOf(context).width >= 900;
    // Longest matching prefix wins, so /biz/quotes does not highlight /biz.
    var selected = 0;
    var best = 0;
    for (var i = 0; i < items.length; i++) {
      final path = items[i].path;
      final matches = path == '/' ? location == '/' : location == path || location.startsWith('$path/');
      if (matches && path.length > best) {
        selected = i;
        best = path.length;
      }
    }
    void go(int index) => context.go(items[index].path);

    return Scaffold(
      appBar: AppBar(
        title: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.location_city_rounded, color: Theme.of(context).colorScheme.primary),
            const SizedBox(width: 10),
            const Text('LocalConnect', style: TextStyle(fontWeight: FontWeight.w800)),
          ],
        ),
      ),
      body: session.loading
          ? const Center(child: CircularProgressIndicator())
          : Row(
              children: [
                if (wide)
                  NavigationRail(
                    selectedIndex: selected,
                    onDestinationSelected: go,
                    labelType: NavigationRailLabelType.all,
                    destinations: [
                      for (final d in items) NavigationRailDestination(icon: Icon(d.icon), label: Text(d.label)),
                    ],
                  ),
                Expanded(child: child),
              ],
            ),
      bottomNavigationBar: wide
          ? null
          : NavigationBar(
              selectedIndex: selected,
              onDestinationSelected: go,
              destinations: [for (final d in items) NavigationDestination(icon: Icon(d.icon), label: d.label)],
            ),
    );
  }
}
