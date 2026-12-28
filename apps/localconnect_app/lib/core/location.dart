import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';

import 'network/api_client.dart';

typedef Position2D = ({double latitude, double longitude});

/// The device position. Only ever asked for after the user taps a control that says so.
class LocationService {
  Future<Position2D> current() async {
    const manual = ' Search by town or area instead.';
    try {
      var permission = await Geolocator.checkPermission();
      if (permission == LocationPermission.denied) {
        permission = await Geolocator.requestPermission();
      }
      if (permission == LocationPermission.deniedForever) {
        throw const ApiException('Location is blocked for LocalConnect. Allow it in your browser or device settings.$manual');
      }
      if (permission == LocationPermission.denied) {
        throw const ApiException('Location permission was not given.$manual');
      }
      final position = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(accuracy: LocationAccuracy.medium, timeLimit: Duration(seconds: 15)),
      );
      return (latitude: coarse(position.latitude), longitude: coarse(position.longitude));
    } on ApiException {
      rethrow;
    } catch (_) {
      // Never surface plugin text: it is not written for users and may describe the device.
      throw const ApiException('Your location is not available right now.$manual');
    }
  }

  /// Three decimals is about 100 m: enough to sort by distance.
  static double coarse(double value) => (value * 1000).round() / 1000;
}

final locationServiceProvider = Provider<LocationService>((ref) => LocationService());
